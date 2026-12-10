-- =============================================================================
-- 05_outbox.sql
-- Fase 4: tabla "outbox" y package PKG_NOTIFICACIONES para las notificaciones de
-- pesos especiales (RabbitMQ y Zendesk).
--
-- Idea: al crear un dato con peso especial, la API inserta en DATOS y en esta
-- tabla EN LA MISMA TRANSACCION. Un servicio en segundo plano lee los pendientes y
-- los envia; si el envio falla, se reintenta mas tarde. Asi no se pierde ningun
-- aviso (esta guardado en la base) y no se avisa de datos que no se guardaron.
--
-- Hay una fila por destino (RABBITMQ y ZENDESK) para que cada uno tenga su propio
-- estado y reintentos: si uno falla, el otro no se vuelve a enviar.
--
-- Todas las horas de la tabla se guardan y comparan en UTC (SYS_EXTRACT_UTC). Con
-- TIMESTAMP y SYSTIMESTAMP mezclados, Oracle convierte con la zona horaria de la
-- SESION y el resultado cambia segun quien se conecte.
--
-- No es parte del enunciado original: es una extension de la base. No modifica
-- PKG_DATOS. Se ejecuta como PRUEBA en FREEPDB1 (F5 en SQL Developer).
-- =============================================================================

CREATE SEQUENCE SEQ_OUTBOX START WITH 1 INCREMENT BY 1 CACHE 20 NOCYCLE;

CREATE TABLE OUTBOX_NOTIFICACIONES (
    ID              NUMBER          NOT NULL,
    DATO_ID         NUMBER          NOT NULL,
    DESTINO         VARCHAR2(20)    NOT NULL,
    ESTADO          VARCHAR2(12)    DEFAULT 'PENDIENTE' NOT NULL,
    INTENTOS        NUMBER(5)       DEFAULT 0 NOT NULL,
    PROXIMO_INTENTO TIMESTAMP       DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
    ULTIMO_ERROR    VARCHAR2(1000),
    CREADO_EN       TIMESTAMP       DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
    ENVIADO_EN      TIMESTAMP,
    CONSTRAINT PK_OUTBOX PRIMARY KEY (ID),
    CONSTRAINT CK_OUTBOX_DESTINO CHECK (DESTINO IN ('RABBITMQ', 'ZENDESK')),
    CONSTRAINT CK_OUTBOX_ESTADO  CHECK (ESTADO IN ('PENDIENTE', 'ENVIADO', 'DESCARTADO')),
    -- Un dato se notifica una sola vez por destino.
    CONSTRAINT UX_OUTBOX_DATO_DESTINO UNIQUE (DATO_ID, DESTINO)
);

COMMENT ON TABLE  OUTBOX_NOTIFICACIONES                 IS 'Notificaciones por enviar a sistemas externos (patron outbox).';
COMMENT ON COLUMN OUTBOX_NOTIFICACIONES.DATO_ID         IS 'ID del dato notificado. Sin clave foranea: si el dato se borra, la notificacion se descarta.';
COMMENT ON COLUMN OUTBOX_NOTIFICACIONES.ESTADO          IS 'PENDIENTE, ENVIADO o DESCARTADO (el dato dejo de existir).';
COMMENT ON COLUMN OUTBOX_NOTIFICACIONES.PROXIMO_INTENTO IS 'Hora UTC. No se intenta antes de ella (espera creciente tras cada fallo).';

-- El servicio busca siempre "pendientes cuyo momento ya llego".
CREATE INDEX IX_OUTBOX_PENDIENTES ON OUTBOX_NOTIFICACIONES (ESTADO, PROXIMO_INTENTO);

CREATE OR REPLACE PACKAGE PKG_NOTIFICACIONES AS

    /**
     * Anota las dos notificaciones (RabbitMQ y Zendesk) de un dato. Se llama en la
     * misma transaccion que SP_INSERTAR. Si el dato ya estaba encolado, lanza
     * ORA-00001.
     */
    PROCEDURE SP_ENCOLAR (
        p_dato_id IN OUTBOX_NOTIFICACIONES.DATO_ID%TYPE
    );

    /**
     * Devuelve hasta p_max notificaciones pendientes cuyo PROXIMO_INTENTO ya paso,
     * las mas antiguas primero. Pensado para un unico servicio de envio.
     */
    PROCEDURE SP_TOMAR_PENDIENTES (
        p_max    IN  PLS_INTEGER,
        p_cursor OUT SYS_REFCURSOR
    );

    /** Marca una notificacion como enviada. */
    PROCEDURE SP_MARCAR_ENVIADO (
        p_id IN OUTBOX_NOTIFICACIONES.ID%TYPE
    );

    /**
     * Registra un fallo de envio: suma un intento y programa el siguiente con espera
     * creciente (5, 10, 20, 40... segundos, con tope de 300).
     */
    PROCEDURE SP_REGISTRAR_FALLO (
        p_id    IN OUTBOX_NOTIFICACIONES.ID%TYPE,
        p_error IN VARCHAR2
    );

    /** Descarta una notificacion que ya no tiene sentido (por ejemplo, el dato fue borrado). */
    PROCEDURE SP_DESCARTAR (
        p_id     IN OUTBOX_NOTIFICACIONES.ID%TYPE,
        p_motivo IN VARCHAR2
    );

END PKG_NOTIFICACIONES;
/

SHOW ERRORS PACKAGE PKG_NOTIFICACIONES

CREATE OR REPLACE PACKAGE BODY PKG_NOTIFICACIONES AS

    PROCEDURE SP_ENCOLAR (
        p_dato_id IN OUTBOX_NOTIFICACIONES.DATO_ID%TYPE
    ) IS
    BEGIN
        INSERT INTO OUTBOX_NOTIFICACIONES (ID, DATO_ID, DESTINO)
        VALUES (SEQ_OUTBOX.NEXTVAL, p_dato_id, 'RABBITMQ');

        INSERT INTO OUTBOX_NOTIFICACIONES (ID, DATO_ID, DESTINO)
        VALUES (SEQ_OUTBOX.NEXTVAL, p_dato_id, 'ZENDESK');
    END SP_ENCOLAR;

    PROCEDURE SP_TOMAR_PENDIENTES (
        p_max    IN  PLS_INTEGER,
        p_cursor OUT SYS_REFCURSOR
    ) IS
    BEGIN
        OPEN p_cursor FOR
            SELECT ID, DATO_ID, DESTINO, INTENTOS
              FROM OUTBOX_NOTIFICACIONES
             WHERE ESTADO = 'PENDIENTE'
               AND PROXIMO_INTENTO <= SYS_EXTRACT_UTC(SYSTIMESTAMP)
             ORDER BY PROXIMO_INTENTO, ID
             FETCH FIRST p_max ROWS ONLY;
    END SP_TOMAR_PENDIENTES;

    PROCEDURE SP_MARCAR_ENVIADO (
        p_id IN OUTBOX_NOTIFICACIONES.ID%TYPE
    ) IS
    BEGIN
        UPDATE OUTBOX_NOTIFICACIONES
           SET ESTADO       = 'ENVIADO',
               ENVIADO_EN   = SYS_EXTRACT_UTC(SYSTIMESTAMP),
               ULTIMO_ERROR = NULL
         WHERE ID = p_id;
    END SP_MARCAR_ENVIADO;

    PROCEDURE SP_REGISTRAR_FALLO (
        p_id    IN OUTBOX_NOTIFICACIONES.ID%TYPE,
        p_error IN VARCHAR2
    ) IS
    BEGIN
        -- En un UPDATE, INTENTOS a la derecha del "=" es el valor anterior: con 0 intentos
        -- previos la espera es de 5 s, con 1 de 10 s, con 2 de 20 s... hasta 300 s.
        UPDATE OUTBOX_NOTIFICACIONES
           SET INTENTOS        = INTENTOS + 1,
               PROXIMO_INTENTO = SYS_EXTRACT_UTC(SYSTIMESTAMP) + NUMTODSINTERVAL(LEAST(5 * POWER(2, INTENTOS), 300), 'SECOND'),
               ULTIMO_ERROR    = SUBSTR(p_error, 1, 1000)
         WHERE ID = p_id
           AND ESTADO = 'PENDIENTE';
    END SP_REGISTRAR_FALLO;

    PROCEDURE SP_DESCARTAR (
        p_id     IN OUTBOX_NOTIFICACIONES.ID%TYPE,
        p_motivo IN VARCHAR2
    ) IS
    BEGIN
        UPDATE OUTBOX_NOTIFICACIONES
           SET ESTADO       = 'DESCARTADO',
               ULTIMO_ERROR = SUBSTR(p_motivo, 1, 1000)
         WHERE ID = p_id
           AND ESTADO = 'PENDIENTE';
    END SP_DESCARTAR;

END PKG_NOTIFICACIONES;
/

SHOW ERRORS PACKAGE BODY PKG_NOTIFICACIONES
