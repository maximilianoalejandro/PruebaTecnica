-- =============================================================================
-- 06_prueba_outbox.sql
-- Prueba de PKG_NOTIFICACIONES (ejecutar tras 05_outbox.sql). Usa el dato ficticio
-- -1 y termina con ROLLBACK: no deja nada en la tabla.
-- Conexion PruebaTecnica, F5.
-- =============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED

DECLARE
    v_cursor SYS_REFCURSOR;
    v_id     NUMBER;
    v_dato   NUMBER;
    v_dest   VARCHAR2(20);
    v_int    NUMBER;
    v_n      PLS_INTEGER;
    v_id_rabbit  NUMBER;
    v_id_zendesk NUMBER;

    -- Cuantas notificaciones pendientes y vencidas devuelve SP_TOMAR_PENDIENTES para el dato -1.
    FUNCTION pendientes RETURN PLS_INTEGER IS
        c SYS_REFCURSOR; i NUMBER; d NUMBER; de VARCHAR2(20); n NUMBER; k PLS_INTEGER := 0;
    BEGIN
        PKG_NOTIFICACIONES.SP_TOMAR_PENDIENTES(100, c);
        LOOP
            FETCH c INTO i, d, de, n;
            EXIT WHEN c%NOTFOUND;
            IF d = -1 THEN k := k + 1; END IF;
        END LOOP;
        CLOSE c;
        RETURN k;
    END;
BEGIN
    -- 1. Encolar crea dos filas pendientes.
    PKG_NOTIFICACIONES.SP_ENCOLAR(-1);
    SELECT COUNT(*) INTO v_n FROM OUTBOX_NOTIFICACIONES WHERE DATO_ID = -1 AND ESTADO = 'PENDIENTE';
    DBMS_OUTPUT.PUT_LINE('1. filas pendientes tras encolar: ' || v_n || ' (esperado 2)');
    DBMS_OUTPUT.PUT_LINE('   TOMAR_PENDIENTES las devuelve: ' || pendientes || ' (esperado 2)');

    -- 2. Encolar dos veces el mismo dato falla por la restriccion unica.
    BEGIN
        PKG_NOTIFICACIONES.SP_ENCOLAR(-1);
        DBMS_OUTPUT.PUT_LINE('2. encolar repetido: NO LANZO ERROR');
    EXCEPTION WHEN OTHERS THEN
        DBMS_OUTPUT.PUT_LINE('2. encolar repetido: ' || SQLCODE || ' (esperado -1)');
    END;

    SELECT ID INTO v_id_rabbit  FROM OUTBOX_NOTIFICACIONES WHERE DATO_ID = -1 AND DESTINO = 'RABBITMQ';
    SELECT ID INTO v_id_zendesk FROM OUTBOX_NOTIFICACIONES WHERE DATO_ID = -1 AND DESTINO = 'ZENDESK';

    -- 3. Un fallo suma un intento y la deja fuera de la lista hasta que pase la espera (5 s).
    PKG_NOTIFICACIONES.SP_REGISTRAR_FALLO(v_id_rabbit, 'RabbitMQ no responde');
    SELECT INTENTOS INTO v_int FROM OUTBOX_NOTIFICACIONES WHERE ID = v_id_rabbit;
    DBMS_OUTPUT.PUT_LINE('3. intentos tras un fallo: ' || v_int || ' (esperado 1)');
    DBMS_OUTPUT.PUT_LINE('   TOMAR_PENDIENTES ahora devuelve: ' || pendientes || ' (esperado 1: solo Zendesk)');

    -- 4. Enviar la de Zendesk la saca de la lista.
    PKG_NOTIFICACIONES.SP_MARCAR_ENVIADO(v_id_zendesk);
    DBMS_OUTPUT.PUT_LINE('4. tras marcar Zendesk enviado, TOMAR_PENDIENTES devuelve: ' || pendientes
        || ' (esperado 0: RabbitMQ espera 5 s)');

    -- 5. La espera creciente: segundo y tercer fallo (10 s y 20 s).
    PKG_NOTIFICACIONES.SP_REGISTRAR_FALLO(v_id_rabbit, 'otra vez');
    PKG_NOTIFICACIONES.SP_REGISTRAR_FALLO(v_id_rabbit, 'y otra');
    SELECT ROUND(EXTRACT(DAY FROM (PROXIMO_INTENTO - SYS_EXTRACT_UTC(SYSTIMESTAMP))) * 86400
               + EXTRACT(HOUR FROM (PROXIMO_INTENTO - SYS_EXTRACT_UTC(SYSTIMESTAMP))) * 3600
               + EXTRACT(MINUTE FROM (PROXIMO_INTENTO - SYS_EXTRACT_UTC(SYSTIMESTAMP))) * 60
               + EXTRACT(SECOND FROM (PROXIMO_INTENTO - SYS_EXTRACT_UTC(SYSTIMESTAMP))))
      INTO v_n FROM OUTBOX_NOTIFICACIONES WHERE ID = v_id_rabbit;
    DBMS_OUTPUT.PUT_LINE('5. tras 3 fallos la espera restante es de ~' || v_n || ' s (esperado ~20)');

    -- 6. Descartar.
    PKG_NOTIFICACIONES.SP_DESCARTAR(v_id_rabbit, 'el dato ya no existe');
    SELECT ESTADO INTO v_dest FROM OUTBOX_NOTIFICACIONES WHERE ID = v_id_rabbit;
    DBMS_OUTPUT.PUT_LINE('6. estado tras descartar: ' || v_dest || ' (esperado DESCARTADO)');

    ROLLBACK;
    SELECT COUNT(*) INTO v_n FROM OUTBOX_NOTIFICACIONES WHERE DATO_ID = -1;
    DBMS_OUTPUT.PUT_LINE('7. filas del dato -1 tras ROLLBACK: ' || v_n || ' (esperado 0)');
END;
/
