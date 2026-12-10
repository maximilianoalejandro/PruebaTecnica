-- =============================================================================
-- 02_medicion_despues.sql
-- Mediciones "DESPUES" de corregir SP_LISTAR (ejecutar tras 01_corregir_sp_listar.sql).
-- Conexion PruebaTecnica, F5. Solo lee.
-- =============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
SET LINESIZE 250
SET PAGESIZE 200
SET TIMING ON

-- -----------------------------------------------------------------------------
-- 1. Tiempo de recorrer todo el cursor (mismas pruebas que el "antes").
-- -----------------------------------------------------------------------------
DECLARE
    v_cursor SYS_REFCURSOR;
    TYPE t_fila IS RECORD (
        id NUMBER, codigo VARCHAR2(32), secuencia INTEGER,
        fecha TIMESTAMP, peso NUMBER, descripcion VARCHAR2(320 CHAR), total NUMBER);
    TYPE t_filas IS TABLE OF t_fila;
    v_filas t_filas;
    v_n     PLS_INTEGER;
    v_ini   PLS_INTEGER;
BEGIN
    FOR i IN 1 .. 3 LOOP
        v_n   := 0;
        v_ini := DBMS_UTILITY.GET_TIME;
        PKG_DATOS.SP_LISTAR(NULL, v_cursor);
        LOOP
            FETCH v_cursor BULK COLLECT INTO v_filas LIMIT 1000;
            EXIT WHEN v_filas.COUNT = 0;
            v_n := v_n + v_filas.COUNT;
        END LOOP;
        CLOSE v_cursor;
        DBMS_OUTPUT.PUT_LINE('Sin filtro, corrida ' || i || ': ' || v_n || ' filas en '
            || ROUND((DBMS_UTILITY.GET_TIME - v_ini) / 100, 2) || ' s');
    END LOOP;

    v_ini := DBMS_UTILITY.GET_TIME;
    PKG_DATOS.SP_LISTAR('COD-00100', v_cursor);
    v_n := 0;
    LOOP
        FETCH v_cursor BULK COLLECT INTO v_filas LIMIT 1000;
        EXIT WHEN v_filas.COUNT = 0;
        v_n := v_n + v_filas.COUNT;
    END LOOP;
    CLOSE v_cursor;
    DBMS_OUTPUT.PUT_LINE('Con filtro COD-00100: ' || v_n || ' filas en '
        || ROUND((DBMS_UTILITY.GET_TIME - v_ini) / 100, 3) || ' s');
END;
/

-- -----------------------------------------------------------------------------
-- 2. Correccion de resultados: el TOTAL_CODIGO nuevo debe coincidir con el que
--    calculaba FN_TOTAL_POR_CODIGO, y el orden debe ser FECHARECEPCION DESC, ID DESC.
--    Esperado: filas = 100000, totales_distintos = 0, orden_incorrecto = 0.
--    Insensible al filtro: tambien se prueba con minusculas y espacios.
-- -----------------------------------------------------------------------------
DECLARE
    v_cursor   SYS_REFCURSOR;
    v_id       NUMBER;
    v_codigo   VARCHAR2(32);
    v_sec      INTEGER;
    v_fecha    TIMESTAMP;
    v_peso     NUMBER;
    v_desc     VARCHAR2(320 CHAR);
    v_total    NUMBER;
    v_filas    PLS_INTEGER := 0;
    v_dif      PLS_INTEGER := 0;
    v_orden    PLS_INTEGER := 0;
    v_fecha_ant TIMESTAMP;
    v_id_ant    NUMBER;
BEGIN
    PKG_DATOS.SP_LISTAR(NULL, v_cursor);
    LOOP
        FETCH v_cursor INTO v_id, v_codigo, v_sec, v_fecha, v_peso, v_desc, v_total;
        EXIT WHEN v_cursor%NOTFOUND;
        v_filas := v_filas + 1;
        IF v_total <> PKG_DATOS.FN_TOTAL_POR_CODIGO(v_codigo) THEN
            v_dif := v_dif + 1;
        END IF;
        IF v_fecha_ant IS NOT NULL
           AND (v_fecha > v_fecha_ant OR (v_fecha = v_fecha_ant AND v_id > v_id_ant)) THEN
            v_orden := v_orden + 1;
        END IF;
        v_fecha_ant := v_fecha;
        v_id_ant    := v_id;
    END LOOP;
    CLOSE v_cursor;
    DBMS_OUTPUT.PUT_LINE('filas=' || v_filas || ', totales_distintos=' || v_dif
        || ', orden_incorrecto=' || v_orden);
END;
/

DECLARE
    v_c1 SYS_REFCURSOR;
    v_c2 SYS_REFCURSOR;
    v_n1 PLS_INTEGER := 0;
    v_n2 PLS_INTEGER := 0;
    v_x  NUMBER;
    v_cod VARCHAR2(32);
    v_s  INTEGER;
    v_f  TIMESTAMP;
    v_p  NUMBER;
    v_d  VARCHAR2(320 CHAR);
    v_t  NUMBER;
BEGIN
    -- Con minusculas y espacios debe dar lo mismo que con el codigo exacto.
    PKG_DATOS.SP_LISTAR('COD-00100', v_c1);
    LOOP FETCH v_c1 INTO v_x, v_cod, v_s, v_f, v_p, v_d, v_t; EXIT WHEN v_c1%NOTFOUND; v_n1 := v_n1 + 1; END LOOP;
    CLOSE v_c1;
    PKG_DATOS.SP_LISTAR('  cod-00100 ', v_c2);
    LOOP FETCH v_c2 INTO v_x, v_cod, v_s, v_f, v_p, v_d, v_t; EXIT WHEN v_c2%NOTFOUND; v_n2 := v_n2 + 1; END LOOP;
    CLOSE v_c2;
    DBMS_OUTPUT.PUT_LINE('filtro exacto=' || v_n1 || ' filas, filtro con minusculas/espacios=' || v_n2
        || ' filas (esperado: 20 y 20)');
END;
/

-- -----------------------------------------------------------------------------
-- 3. Plan real de la consulta nueva, con y sin filtro (copia de las dos ramas
--    de SP_LISTAR con hint para capturar estadisticas).
-- -----------------------------------------------------------------------------
DECLARE
    v_n PLS_INTEGER := 0;
BEGIN
    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_NUEVO_SIN */
               d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION,
               COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         ORDER BY d.FECHARECEPCION DESC, d.ID DESC
    ) LOOP
        v_n := v_n + 1;
    END LOOP;
    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_NUEVO_CON */
               d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION,
               COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         WHERE d.CODIGO = UPPER(TRIM('COD-00100'))
         ORDER BY d.FECHARECEPCION DESC, d.ID DESC
    ) LOOP
        v_n := v_n + 1;
    END LOOP;
END;
/

SELECT s.sql_id, s.child_number, p.plan_table_output
  FROM (SELECT sql_id, child_number
          FROM V$SQL
         WHERE sql_text LIKE 'SELECT /*+ GATHER_PLAN_STATISTICS DIAG_NUEVO_%') s,
       TABLE(DBMS_XPLAN.DISPLAY_CURSOR(s.sql_id, s.child_number, 'ALLSTATS LAST')) p;
