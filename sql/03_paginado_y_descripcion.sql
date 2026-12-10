-- =============================================================================
-- 03_paginado_y_descripcion.sql
-- Fase 2: agrega a PKG_DATOS dos procedimientos nuevos.
--   * SP_LISTAR_PAGINADO: una pagina del listado, con TOTAL_CODIGO y el total
--     de registros.
--   * SP_ACTUALIZAR_DESCRIPCION: actualiza solo la descripcion.
--
-- Recrea la ESPECIFICACION y el BODY completos (Oracle no permite agregar un
-- procedimiento suelto a un package). Este script incluye tambien la version
-- corregida de SP_LISTAR de 01_corregir_sp_listar.sql, de modo que reemplaza a
-- ese script. En una base nueva: primero los scripts del entorno (esquema y
-- carga inicial) y luego este archivo.
-- Se ejecuta como PRUEBA en FREEPDB1 (F5 en SQL Developer).
-- =============================================================================

CREATE OR REPLACE PACKAGE PKG_DATOS AS

    -- Codigo de error de aplicacion cuando el ID solicitado no existe.
    C_ERR_NO_EXISTE CONSTANT PLS_INTEGER := -20001;

    /**
     * Inserta un dato. El ID se toma de SEQ_DATOS y se devuelve en p_id.
     * Si CODIGO + SECUENCIA ya existen, Oracle lanza ORA-00001.
     */
    PROCEDURE SP_INSERTAR (
        p_codigo          IN  DATOS.CODIGO%TYPE,
        p_secuencia       IN  DATOS.SECUENCIA%TYPE,
        p_fecha_recepcion IN  DATOS.FECHARECEPCION%TYPE,
        p_peso            IN  DATOS.PESO%TYPE,
        p_descripcion     IN  DATOS.DESCRIPCION%TYPE DEFAULT NULL,
        p_id              OUT DATOS.ID%TYPE
    );

    /**
     * Devuelve el dato con el ID indicado.
     * Si no existe, el cursor no trae filas.
     */
    PROCEDURE SP_OBTENER (
        p_id     IN  DATOS.ID%TYPE,
        p_cursor OUT SYS_REFCURSOR
    );

    /**
     * Lista los datos, del mas reciente al mas antiguo (desempate por ID),
     * junto con la cantidad de registros de cada codigo (TOTAL_CODIGO).
     * p_codigo es un filtro opcional (NULL = todos). Se ignoran mayusculas y
     * espacios en el parametro.
     */
    PROCEDURE SP_LISTAR (
        p_codigo IN  DATOS.CODIGO%TYPE DEFAULT NULL,
        p_cursor OUT SYS_REFCURSOR
    );

    /**
     * Devuelve una pagina del mismo listado que SP_LISTAR (mismas columnas,
     * mismo orden, incluido TOTAL_CODIGO).
     *   p_pagina : numero de pagina, desde 1.
     *   p_tamano : filas por pagina, mayor que 0.
     *   p_total  : total de registros de la tabla (para calcular las paginas).
     * Una pagina mas alla de la ultima devuelve el cursor vacio.
     * La validacion de p_pagina y p_tamano es responsabilidad de quien llama.
     */
    PROCEDURE SP_LISTAR_PAGINADO (
        p_pagina IN  PLS_INTEGER,
        p_tamano IN  PLS_INTEGER,
        p_total  OUT NUMBER,
        p_cursor OUT SYS_REFCURSOR
    );

    /**
     * Actualiza el dato con el ID indicado.
     * Lanza C_ERR_NO_EXISTE (-20001) si el ID no existe.
     */
    PROCEDURE SP_ACTUALIZAR (
        p_id              IN DATOS.ID%TYPE,
        p_codigo          IN DATOS.CODIGO%TYPE,
        p_secuencia       IN DATOS.SECUENCIA%TYPE,
        p_fecha_recepcion IN DATOS.FECHARECEPCION%TYPE,
        p_peso            IN DATOS.PESO%TYPE,
        p_descripcion     IN DATOS.DESCRIPCION%TYPE
    );

    /**
     * Actualiza SOLO la descripcion del dato con el ID indicado. Con
     * p_descripcion NULL se borra la descripcion.
     * Lanza C_ERR_NO_EXISTE (-20001) si el ID no existe.
     */
    PROCEDURE SP_ACTUALIZAR_DESCRIPCION (
        p_id          IN DATOS.ID%TYPE,
        p_descripcion IN DATOS.DESCRIPCION%TYPE
    );

    /**
     * Elimina el dato con el ID indicado.
     * Lanza C_ERR_NO_EXISTE (-20001) si el ID no existe.
     */
    PROCEDURE SP_ELIMINAR (
        p_id IN DATOS.ID%TYPE
    );

    /**
     * Cantidad de registros que tiene un codigo.
     */
    FUNCTION FN_TOTAL_POR_CODIGO (
        p_codigo IN DATOS.CODIGO%TYPE
    ) RETURN NUMBER;

END PKG_DATOS;
/

SHOW ERRORS PACKAGE PKG_DATOS

CREATE OR REPLACE PACKAGE BODY PKG_DATOS AS

    PROCEDURE SP_INSERTAR (
        p_codigo          IN  DATOS.CODIGO%TYPE,
        p_secuencia       IN  DATOS.SECUENCIA%TYPE,
        p_fecha_recepcion IN  DATOS.FECHARECEPCION%TYPE,
        p_peso            IN  DATOS.PESO%TYPE,
        p_descripcion     IN  DATOS.DESCRIPCION%TYPE DEFAULT NULL,
        p_id              OUT DATOS.ID%TYPE
    ) IS
    BEGIN
        INSERT INTO DATOS (ID, CODIGO, SECUENCIA, FECHARECEPCION, PESO, DESCRIPCION)
        VALUES (SEQ_DATOS.NEXTVAL, p_codigo, p_secuencia, p_fecha_recepcion, p_peso, p_descripcion)
        RETURNING ID INTO p_id;
    END SP_INSERTAR;

    PROCEDURE SP_OBTENER (
        p_id     IN  DATOS.ID%TYPE,
        p_cursor OUT SYS_REFCURSOR
    ) IS
    BEGIN
        OPEN p_cursor FOR
            SELECT ID, CODIGO, SECUENCIA, FECHARECEPCION, PESO, DESCRIPCION
              FROM DATOS
             WHERE ID = p_id;
    END SP_OBTENER;

    PROCEDURE SP_LISTAR (
        p_codigo IN  DATOS.CODIGO%TYPE DEFAULT NULL,
        p_cursor OUT SYS_REFCURSOR
    ) IS
        -- Se normaliza una sola vez el parametro. En Oracle una cadena vacia o
        -- de solo espacios queda NULL tras TRIM y se trata como "sin filtro".
        v_codigo DATOS.CODIGO%TYPE := UPPER(TRIM(p_codigo));
    BEGIN
        IF v_codigo IS NULL THEN
            OPEN p_cursor FOR
                SELECT d.ID,
                       d.CODIGO,
                       d.SECUENCIA,
                       d.FECHARECEPCION,
                       d.PESO,
                       d.DESCRIPCION,
                       COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
                  FROM DATOS d
                 ORDER BY d.FECHARECEPCION DESC, d.ID DESC;
        ELSE
            OPEN p_cursor FOR
                SELECT d.ID,
                       d.CODIGO,
                       d.SECUENCIA,
                       d.FECHARECEPCION,
                       d.PESO,
                       d.DESCRIPCION,
                       COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
                  FROM DATOS d
                 WHERE d.CODIGO = v_codigo
                 ORDER BY d.FECHARECEPCION DESC, d.ID DESC;
        END IF;
    END SP_LISTAR;

    PROCEDURE SP_LISTAR_PAGINADO (
        p_pagina IN  PLS_INTEGER,
        p_tamano IN  PLS_INTEGER,
        p_total  OUT NUMBER,
        p_cursor OUT SYS_REFCURSOR
    ) IS
        v_desplazamiento PLS_INTEGER := (p_pagina - 1) * p_tamano;
    BEGIN
        -- Total de registros, para que quien llama calcule el total de paginas.
        SELECT COUNT(*) INTO p_total FROM DATOS;

        -- Primero se corta la pagina (vista interna) y despues se calcula
        -- TOTAL_CODIGO solo para esas filas, con el indice de CODIGO. Si se
        -- usara COUNT(*) OVER (PARTITION BY CODIGO) en la vista interna, Oracle
        -- calcularia la ventana sobre las 100.000 filas antes de cortar.
        OPEN p_cursor FOR
            SELECT p.ID,
                   p.CODIGO,
                   p.SECUENCIA,
                   p.FECHARECEPCION,
                   p.PESO,
                   p.DESCRIPCION,
                   (SELECT COUNT(*) FROM DATOS t WHERE t.CODIGO = p.CODIGO) AS TOTAL_CODIGO
              FROM (SELECT d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION
                      FROM DATOS d
                     ORDER BY d.FECHARECEPCION DESC, d.ID DESC
                    OFFSET v_desplazamiento ROWS FETCH NEXT p_tamano ROWS ONLY) p
             ORDER BY p.FECHARECEPCION DESC, p.ID DESC;
    END SP_LISTAR_PAGINADO;

    PROCEDURE SP_ACTUALIZAR (
        p_id              IN DATOS.ID%TYPE,
        p_codigo          IN DATOS.CODIGO%TYPE,
        p_secuencia       IN DATOS.SECUENCIA%TYPE,
        p_fecha_recepcion IN DATOS.FECHARECEPCION%TYPE,
        p_peso            IN DATOS.PESO%TYPE,
        p_descripcion     IN DATOS.DESCRIPCION%TYPE
    ) IS
    BEGIN
        UPDATE DATOS
           SET CODIGO         = p_codigo,
               SECUENCIA      = p_secuencia,
               FECHARECEPCION = p_fecha_recepcion,
               PESO           = p_peso,
               DESCRIPCION    = p_descripcion
         WHERE ID = p_id;

        IF SQL%ROWCOUNT = 0 THEN
            RAISE_APPLICATION_ERROR(C_ERR_NO_EXISTE, 'No existe un dato con ID ' || p_id);
        END IF;
    END SP_ACTUALIZAR;

    PROCEDURE SP_ACTUALIZAR_DESCRIPCION (
        p_id          IN DATOS.ID%TYPE,
        p_descripcion IN DATOS.DESCRIPCION%TYPE
    ) IS
    BEGIN
        UPDATE DATOS
           SET DESCRIPCION = p_descripcion
         WHERE ID = p_id;

        IF SQL%ROWCOUNT = 0 THEN
            RAISE_APPLICATION_ERROR(C_ERR_NO_EXISTE, 'No existe un dato con ID ' || p_id);
        END IF;
    END SP_ACTUALIZAR_DESCRIPCION;

    PROCEDURE SP_ELIMINAR (
        p_id IN DATOS.ID%TYPE
    ) IS
    BEGIN
        DELETE FROM DATOS
         WHERE ID = p_id;

        IF SQL%ROWCOUNT = 0 THEN
            RAISE_APPLICATION_ERROR(C_ERR_NO_EXISTE, 'No existe un dato con ID ' || p_id);
        END IF;
    END SP_ELIMINAR;

    FUNCTION FN_TOTAL_POR_CODIGO (
        p_codigo IN DATOS.CODIGO%TYPE
    ) RETURN NUMBER IS
        v_total NUMBER;
    BEGIN
        SELECT COUNT(*)
          INTO v_total
          FROM DATOS
         WHERE CODIGO = p_codigo;
        RETURN v_total;
    END FN_TOTAL_POR_CODIGO;

END PKG_DATOS;
/

SHOW ERRORS PACKAGE BODY PKG_DATOS
