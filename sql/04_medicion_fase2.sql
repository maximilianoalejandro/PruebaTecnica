-- =============================================================================
-- 04_medicion_fase2.sql
-- Pruebas y mediciones de la Fase 2 (ejecutar tras 03_paginado_y_descripcion.sql).
-- Conexion PruebaTecnica, F5. Las pruebas de SP_ACTUALIZAR_DESCRIPCION modifican
-- una fila y al final hacen ROLLBACK, asi que los datos quedan como estaban.
-- =============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
SET LINESIZE 250
SET PAGESIZE 200
SET TIMING ON

-- -----------------------------------------------------------------------------
-- 1. SP_LISTAR_PAGINADO devuelve lo mismo que la fila correspondiente de
--    SP_LISTAR (mismo ID y mismo TOTAL_CODIGO, en el mismo orden).
--    Esperado: filas=20 y diferencias=0 en las paginas 1, 2, 2500 y 5000;
--    total=100000; pagina 5001 (fuera de rango) = 0 filas.
-- -----------------------------------------------------------------------------
DECLARE
    TYPE t_fila IS RECORD (
        id NUMBER, codigo VARCHAR2(32), secuencia INTEGER,
        fecha TIMESTAMP, peso NUMBER, descripcion VARCHAR2(320 CHAR), total NUMBER);
    TYPE t_filas IS TABLE OF t_fila;
    v_todas t_filas;
    v_pag   t_filas;
    v_c     SYS_REFCURSOR;
    v_total NUMBER;
    v_dif   PLS_INTEGER;
    v_idx   PLS_INTEGER;
BEGIN
    PKG_DATOS.SP_LISTAR(NULL, v_c);
    FETCH v_c BULK COLLECT INTO v_todas;
    CLOSE v_c;

    FOR pg IN (SELECT COLUMN_VALUE AS n FROM TABLE(SYS.ODCINUMBERLIST(1, 2, 2500, 5000, 5001))) LOOP
        PKG_DATOS.SP_LISTAR_PAGINADO(pg.n, 20, v_total, v_c);
        FETCH v_c BULK COLLECT INTO v_pag;
        CLOSE v_c;
        v_dif := 0;
        FOR i IN 1 .. v_pag.COUNT LOOP
            v_idx := (pg.n - 1) * 20 + i;
            IF v_todas(v_idx).id <> v_pag(i).id
               OR v_todas(v_idx).total <> v_pag(i).total THEN
                v_dif := v_dif + 1;
            END IF;
        END LOOP;
        DBMS_OUTPUT.PUT_LINE('pagina ' || pg.n || ': filas=' || v_pag.COUNT
            || ', total=' || v_total || ', diferencias=' || v_dif);
    END LOOP;
END;
/

-- -----------------------------------------------------------------------------
-- 2. Tiempo de pedir una pagina (3 corridas por pagina). Incluye el COUNT(*)
--    del total.
-- -----------------------------------------------------------------------------
DECLARE
    v_c     SYS_REFCURSOR;
    v_total NUMBER;
    v_ini   PLS_INTEGER;
    TYPE t_fila IS RECORD (
        id NUMBER, codigo VARCHAR2(32), secuencia INTEGER,
        fecha TIMESTAMP, peso NUMBER, descripcion VARCHAR2(320 CHAR), total NUMBER);
    TYPE t_filas IS TABLE OF t_fila;
    v_f     t_filas;
BEGIN
    FOR pg IN (SELECT COLUMN_VALUE AS n FROM TABLE(SYS.ODCINUMBERLIST(1, 2500, 5000))) LOOP
        FOR i IN 1 .. 3 LOOP
            v_ini := DBMS_UTILITY.GET_TIME;
            PKG_DATOS.SP_LISTAR_PAGINADO(pg.n, 20, v_total, v_c);
            FETCH v_c BULK COLLECT INTO v_f;
            CLOSE v_c;
            DBMS_OUTPUT.PUT_LINE('pagina ' || pg.n || ', corrida ' || i || ': '
                || v_f.COUNT || ' filas en ' || ROUND((DBMS_UTILITY.GET_TIME - v_ini) / 100, 3) || ' s');
        END LOOP;
    END LOOP;
END;
/

-- -----------------------------------------------------------------------------
-- 3. Planes reales: pagina 1, pagina 2500 (desplazamiento 49.980) y el COUNT(*)
--    del total.
-- -----------------------------------------------------------------------------
DECLARE
    v_n PLS_INTEGER := 0;
BEGIN
    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_PAG_1 */
               p.ID, p.CODIGO, p.SECUENCIA, p.FECHARECEPCION, p.PESO, p.DESCRIPCION,
               (SELECT COUNT(*) FROM DATOS t WHERE t.CODIGO = p.CODIGO) AS TOTAL_CODIGO
          FROM (SELECT d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION
                  FROM DATOS d
                 ORDER BY d.FECHARECEPCION DESC, d.ID DESC
                OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY) p
         ORDER BY p.FECHARECEPCION DESC, p.ID DESC
    ) LOOP v_n := v_n + 1; END LOOP;

    FOR r IN (
        SELECT /*+ GATHER_PLAN_STATISTICS DIAG_PAG_2500 */
               p.ID, p.CODIGO, p.SECUENCIA, p.FECHARECEPCION, p.PESO, p.DESCRIPCION,
               (SELECT COUNT(*) FROM DATOS t WHERE t.CODIGO = p.CODIGO) AS TOTAL_CODIGO
          FROM (SELECT d.ID, d.CODIGO, d.SECUENCIA, d.FECHARECEPCION, d.PESO, d.DESCRIPCION
                  FROM DATOS d
                 ORDER BY d.FECHARECEPCION DESC, d.ID DESC
                OFFSET 49980 ROWS FETCH NEXT 20 ROWS ONLY) p
         ORDER BY p.FECHARECEPCION DESC, p.ID DESC
    ) LOOP v_n := v_n + 1; END LOOP;

    FOR r IN (SELECT /*+ GATHER_PLAN_STATISTICS DIAG_PAG_TOTAL */ COUNT(*) AS n FROM DATOS) LOOP
        v_n := v_n + 1;
    END LOOP;
END;
/

SELECT s.sql_id, s.child_number, p.plan_table_output
  FROM (SELECT sql_id, child_number
          FROM V$SQL
         WHERE sql_text LIKE 'SELECT /*+ GATHER_PLAN_STATISTICS DIAG_PAG_%') s,
       TABLE(DBMS_XPLAN.DISPLAY_CURSOR(s.sql_id, s.child_number, 'ALLSTATS LAST')) p;

-- -----------------------------------------------------------------------------
-- 4. SP_ACTUALIZAR_DESCRIPCION (todo se deshace con ROLLBACK al final).
--    Esperado:
--      con texto      -> 'descripcion de prueba'
--      con NULL       -> NULL (se borra)
--      ID inexistente -> ORA-20001
--      321 caracteres -> ORA-12899 (la columna admite 320)
--      otras columnas -> sin cambios
-- -----------------------------------------------------------------------------
DECLARE
    v_id      DATOS.ID%TYPE;
    v_antes   DATOS%ROWTYPE;
    v_despues DATOS%ROWTYPE;
    v_desc    DATOS.DESCRIPCION%TYPE;
BEGIN
    SELECT MIN(ID) INTO v_id FROM DATOS;
    SELECT * INTO v_antes FROM DATOS WHERE ID = v_id;

    PKG_DATOS.SP_ACTUALIZAR_DESCRIPCION(v_id, 'descripcion de prueba');
    SELECT DESCRIPCION INTO v_desc FROM DATOS WHERE ID = v_id;
    DBMS_OUTPUT.PUT_LINE('con texto: ' || v_desc);

    PKG_DATOS.SP_ACTUALIZAR_DESCRIPCION(v_id, NULL);
    SELECT DESCRIPCION INTO v_desc FROM DATOS WHERE ID = v_id;
    DBMS_OUTPUT.PUT_LINE('con NULL: ' || NVL(v_desc, '<NULL>'));

    SELECT * INTO v_despues FROM DATOS WHERE ID = v_id;
    DBMS_OUTPUT.PUT_LINE('otras columnas sin cambios: '
        || CASE WHEN v_antes.CODIGO = v_despues.CODIGO
                 AND v_antes.SECUENCIA = v_despues.SECUENCIA
                 AND v_antes.FECHARECEPCION = v_despues.FECHARECEPCION
                 AND v_antes.PESO = v_despues.PESO
                THEN 'SI' ELSE 'NO' END);

    BEGIN
        PKG_DATOS.SP_ACTUALIZAR_DESCRIPCION(-1, 'x');
        DBMS_OUTPUT.PUT_LINE('ID inexistente: NO LANZO ERROR');
    EXCEPTION WHEN OTHERS THEN
        DBMS_OUTPUT.PUT_LINE('ID inexistente: ' || SQLCODE);
    END;

    BEGIN
        PKG_DATOS.SP_ACTUALIZAR_DESCRIPCION(v_id, RPAD('a', 321, 'a'));
        DBMS_OUTPUT.PUT_LINE('321 caracteres: NO LANZO ERROR');
    EXCEPTION WHEN OTHERS THEN
        DBMS_OUTPUT.PUT_LINE('321 caracteres: ' || SQLCODE);
    END;

    ROLLBACK;
END;
/
