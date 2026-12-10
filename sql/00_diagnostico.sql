-- =============================================================================
-- 00_diagnostico.sql
-- Mediciones "ANTES" de corregir PKG_DATOS.SP_LISTAR.
-- Ejecutar en SQL Developer, conexion PruebaTecnica, con "Ejecutar script" (F5).
-- No modifica nada: solo lee y consulta vistas V$.
-- Si alguna consulta a V$ da ORA-00942, avisar: falta un GRANT SELECT_CATALOG_ROLE
-- y hay una alternativa.
-- =============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
SET LINESIZE 250
SET PAGESIZE 200
SET TIMING ON

-- -----------------------------------------------------------------------------
-- 0. Datos de referencia
-- -----------------------------------------------------------------------------
SELECT COUNT(*) AS filas, COUNT(DISTINCT CODIGO) AS codigos FROM DATOS;

-- -----------------------------------------------------------------------------
-- 1. Tiempo de recorrer TODO el cursor de SP_LISTAR (sin filtro).
--    Equivale a que la API lea las 100.000 filas. Se mide 3 veces: la primera
--    puede ser mas lenta por cache.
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

    -- Con filtro (un codigo = 20 filas)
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
-- 2. Cuantas veces se ejecuto la consulta interna de FN_TOTAL_POR_CODIGO.
--    Es la sentencia "SELECT COUNT(*) FROM DATOS WHERE CODIGO = :B1".
--    Esperado: ~100.000 ejecuciones por cada recorrido completo (1 por fila).
-- -----------------------------------------------------------------------------
SELECT sql_id, executions, buffer_gets, ROUND(elapsed_time / 1e6, 2) AS seg_total,
       SUBSTR(sql_text, 1, 80) AS sql_text
  FROM V$SQL
 WHERE UPPER(sql_text) LIKE 'SELECT COUNT(*)%FROM DATOS%WHERE CODIGO = :B1%'
 ORDER BY executions DESC;

-- -----------------------------------------------------------------------------
-- 3. Plan REAL de la consulta de SP_LISTAR (misma sentencia, con hint para
--    capturar estadisticas reales). Se recorre completa dentro de PL/SQL.
-- -----------------------------------------------------------------------------
DECLARE
    v_n PLS_INTEGER := 0;
BEGIN
    -- 3a. Sin filtro
    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_SIN_FILTRO */
               d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION,
               PKG_DATOS.FN_TOTAL_POR_CODIGO(d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         WHERE (NULL IS NULL OR UPPER(TRIM(d.CODIGO)) = UPPER(TRIM(NULL)))
         ORDER BY TO_CHAR(d.FECHARECEPCION, 'YYYYMMDDHH24MISSFF6') DESC
    ) LOOP
        v_n := v_n + 1;
    END LOOP;
    -- 3b. Con filtro
    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_CON_FILTRO */
               d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION,
               PKG_DATOS.FN_TOTAL_POR_CODIGO(d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         WHERE ('COD-00100' IS NULL OR UPPER(TRIM(d.CODIGO)) = UPPER(TRIM('COD-00100')))
         ORDER BY TO_CHAR(d.FECHARECEPCION, 'YYYYMMDDHH24MISSFF6') DESC
    ) LOOP
        v_n := v_n + 1;
    END LOOP;
END;
/

-- Plan sin filtro
SELECT p.plan_table_output
  FROM (SELECT sql_id, child_number FROM V$SQL
         WHERE sql_text LIKE 'SELECT /*+ GATHER_PLAN_STATISTICS DIAG_SIN_FILTRO%'
         FETCH FIRST 1 ROWS ONLY) s,
       TABLE(DBMS_XPLAN.DISPLAY_CURSOR(s.sql_id, s.child_number, 'ALLSTATS LAST')) p;

-- Plan con filtro
SELECT p.plan_table_output
  FROM (SELECT sql_id, child_number FROM V$SQL
         WHERE sql_text LIKE 'SELECT /*+ GATHER_PLAN_STATISTICS DIAG_CON_FILTRO%'
         FETCH FIRST 1 ROWS ONLY) s,
       TABLE(DBMS_XPLAN.DISPLAY_CURSOR(s.sql_id, s.child_number, 'ALLSTATS LAST')) p;

-- -----------------------------------------------------------------------------
-- 4. Inconsistencias de datos que afectan al filtro y al total
--    (codigos con espacios o minusculas). Esperado: 0 filas.
-- -----------------------------------------------------------------------------
SELECT COUNT(*) AS codigos_no_normalizados
  FROM DATOS
 WHERE CODIGO <> UPPER(TRIM(CODIGO));

-- -----------------------------------------------------------------------------
-- 5. Indices existentes en DATOS
-- -----------------------------------------------------------------------------
SELECT index_name, uniqueness, column_name, column_position
  FROM USER_IND_COLUMNS
  JOIN USER_INDEXES USING (index_name, table_name)
 WHERE table_name = 'DATOS'
 ORDER BY index_name, column_position;
