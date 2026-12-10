# Plan de trabajo: prueba técnica Backend .NET

Archivo de seguimiento interno. Resume el enunciado, las decisiones tomadas y el estado de cada fase, para poder retomar el trabajo sin depender del historial del chat. No es el README de la entrega.

## Contexto
- **Enunciado y entorno:** `C:\Users\maxim\Desktop\Portafolio\Zendesk\prueba-tecnica\INSTRUCCIONES.md`, con `docker-compose.yml` y los scripts de `oracle/sql`.
- **Plazo:** 10-12-2026, 18:00, hora de Chile (`America/Santiago`). Se evalúa el último commit antes de esa hora.
- **Entorno:** levantado con `docker compose up -d`. `verificar.ps1` terminó con "Entorno listo."
- **Conexiones:**
  - Oracle: `User Id=prueba;Password=prueba;Data Source=localhost:1521/FREEPDB1`. En SQL Developer, conexión `PruebaTecnica` por **nombre de servicio** `FREEPDB1`.
  - RabbitMQ: `amqp://prueba:prueba@localhost:5672/`, cola durable `pesos_especiales`, consola en `http://localhost:15672`.
  - Zendesk (mock): `http://localhost:8084`, Basic `ejemplo@pruebatecnica.com/token:TJM57hPjBSfsLJhg`. Operaciones: crear ticket, ver ticket, ver comentarios y buscar solo por `external_id`. Los tickets viven en memoria.
- **SDK:** `global.json` fija .NET 8 (8.0.428 instalado, `rollForward: latestFeature`).

## Decisiones tomadas
| # | Tema | Decisión | Motivo |
|---|---|---|---|
| 1 | Estilo de API | **Controladores** | Comentarios XML y `[ProducesResponseType]` más claros. Mismo esquema que BackenNet |
| 2 | Acceso a datos | **ADO.NET con ODP.NET** (`Oracle.ManagedDataAccess.Core`) | Todo pasa por procedimientos con `SYS_REFCURSOR` y parámetros `OUT` |
| 3 | Documentación | **Swashbuckle + Swagger UI** | Una sola librería. En .NET 8 no existe `AddOpenApi()` |
| 4 | Notificaciones | **Outbox en Oracle + `BackgroundService`** | Si RabbitMQ o Zendesk fallan, no se pierde nada, ni siquiera al reiniciar la API |
| 5 | Repositorio | `C:\Users\maxim\Desktop\Portafolio\prueba-tecnica-api` | Separado del proyecto Zendesk |

### Decisiones de comportamiento (anotar en el README)
- El filtro por código de `SP_LISTAR` se normaliza en el parámetro (`UPPER(TRIM(p_codigo))`) y compara la columna sin funciones, para poder usar el índice. Los códigos cargados ya están en mayúsculas.
- Página fuera de rango: 200 con la lista vacía y los totales.
- `PATCH` sin `descripcion`: 400. `descripcion: null`: borra la descripción. Cualquier otro campo: 400 y no llega a la base.
- Umbral de notificación: `Peso > 100.64` estricto, comparado como `decimal`.
- `SP_LISTAR` usa dos `OPEN` separados (con y sin filtro) en vez de `(p IS NULL OR col = p)`: con el `OR` Oracle prepara un único plan para ambos casos y suele no usar el índice por `CODIGO`. El comportamiento para quien llama es el mismo que el original (NULL = todos). Diferencia menor: un código de solo espacios ahora equivale a "sin filtro" (TRIM lo deja NULL); la API lo rechaza antes. Justificar en el README.
- `SP_LISTAR_PAGINADO` corta la página primero y calcula `TOTAL_CODIGO` solo para esas filas (subconsulta con el índice), porque `COUNT(*) OVER` antes del corte se calcularía sobre las 100.000 filas en cada petición. El total de registros sale de un `COUNT(*)` aparte (`p_total`).
  - **Para el README, por qué subconsulta y no ventana en la paginación:** una función de ventana (`COUNT(*) OVER (PARTITION BY CODIGO)`) se calcula antes de `OFFSET ... FETCH`, así que sobre las 100.000 filas en cada petición para luego descartar 99.980. La subconsulta `(SELECT COUNT(*) FROM DATOS t WHERE t.CODIGO = p.CODIGO)` va fuera de la vista que corta la página, así que se ejecuta solo para las 20 filas (plan: `Starts = 20`, `INDEX RANGE SCAN` sobre `UX_DATOS_COD_SEC`, 22 buffers). No repite el problema original: allí la función PL/SQL se llamaba 100.000 veces, aquí es SQL puro y 20 veces. Criterio: muchas filas devueltas (`SP_LISTAR`) = ventana; trozo pequeño (página) = subconsulta después del corte. Página 1 medida en 0,02 s.
- `SP_ACTUALIZAR_DESCRIPCION` no lo pide el enunciado; se agregó porque `SP_ACTUALIZAR` reescribe las 5 columnas. Usarlo desde la API exigiría leer y reenviar los otros 4 valores: dos consultas y una condición de carrera (se pisaría un cambio concurrente). Con un `UPDATE` que solo toca `DESCRIPCION` ningún otro campo puede cambiar desde la base. Justificar en el README.

## Estructura
```
global.json
PruebaTecnica.sln
src/PruebaTecnica.Api/       API .NET 8 (controladores)
tests/PruebaTecnica.Tests/   xUnit
sql/                         scripts de corrección y extensiones de la base
PLAN.md                      este archivo
README.md                    entregable (fase 7)
```

## Fases
| Fase | Contenido | Tareas del enunciado | Estado |
|---|---|---|---|
| 0 | Repositorio, solución, proyectos y plan | — | Hecha |
| 1 | Diagnóstico y corrección de `SP_LISTAR`, con mediciones antes y después | 2 | Hecha |
| 2 | `SP_LISTAR_PAGINADO` y `SP_ACTUALIZAR_DESCRIPCION` | 3, 8 | Hecha |
| 3 | API: CRUD, paginación, actualización restringida, validaciones, códigos HTTP y ProblemDetails | 1, 3, 4, 8, 9 | Hecha |
| 4 | Notificación de pesos especiales: outbox, RabbitMQ y Zendesk idempotente por `external_id` | 7 | Hecha |
| 5 | Comentarios XML, OpenAPI y Swagger UI con todos los códigos declarados | 5, 6 | Hecha |
| 6 | Extras: pruebas y `Dockerfile` | Extras | Hecha |
| 7 | README y prueba desde cero | Entregables | Hecha (sin prueba desde cero con `down -v`) |

## Fase 1: problemas detectados al leer `SP_LISTAR` (por confirmar con mediciones)
1. `FN_TOTAL_POR_CODIGO(d.CODIGO)` en el `SELECT`: una consulta extra por fila (100.000) y cambios de contexto entre SQL y PL/SQL. Corrección: `COUNT(*) OVER (PARTITION BY d.CODIGO)`.
2. `UPPER(TRIM(d.CODIGO))` en el `WHERE`: impide usar `UX_DATOS_COD_SEC`. Corrección: normalizar solo el parámetro.
3. `ORDER BY TO_CHAR(d.FECHARECEPCION, ...)`: ordena textos y no puede usar un índice. Corrección: `ORDER BY FECHARECEPCION DESC, ID DESC`, más un índice si las mediciones lo justifican.
4. Orden sin desempate: la paginación puede repetir o perder filas. Corrección: `ID` como desempate.
- Inconsistencia: el filtro ignora mayúsculas y `FN_TOTAL_POR_CODIGO` cuenta por el valor exacto.

## Mapeo de errores a HTTP
| Origen | HTTP |
|---|---|
| Validación de entrada / campo no permitido en `PATCH` | 400 |
| Cursor vacío en `SP_OBTENER` / `ORA-20001` | 404 |
| `ORA-00001` (código + secuencia repetidos) | 409 |
| Cualquier otro error | 500 (sin detalle interno) |
Todos en formato ProblemDetails (RFC 9457) y declarados en OpenAPI.

## Cómo retomar en una sesión nueva
1. Leer este archivo completo y `INSTRUCCIONES.md` (ruta en "Contexto").
2. Revisar `git log --oneline` y la tabla de fases para saber dónde quedó el trabajo.
3. Confirmar que el entorno sigue arriba: `docker compose ps` en la carpeta `prueba-tecnica` (los tres servicios en `healthy`).

### Pendientes inmediatos
- Ninguno del enunciado. Opcional: prueba desde cero con `docker compose down -v` (la hace el usuario) y pruebas de integración.

### Forma de trabajo acordada
- Responder en español y explicar paso a paso: el usuario quiere entender cada pieza para poder defenderla en la entrevista. Viene de SQL Server y .NET; conviene comparar con T-SQL cuando ayude.
- El usuario maneja Docker él mismo (levantar, detener, `down -v`). Darle los comandos explicados, no ejecutarlos.
- Las mediciones en la base las ejecuta el usuario en SQL Developer; se le preparan los scripts.
- Cuando pida un plan o pregunte algo, no ejecutar cambios hasta que confirme.
- Commit al cerrar cada fase y actualizar este archivo ("Fases" y "Registro de avance").

## Registro de avance
- Fase 0: repositorio creado, `global.json` con .NET 8, solución con `PruebaTecnica.Api` (plantilla webapi con controladores y Swashbuckle) y `PruebaTecnica.Tests` (xUnit). Se quitó el ejemplo WeatherForecast.
- Fase 1, mediciones "antes" (`sql/00_diagnostico.sql`, ejecutado por el usuario): `SP_LISTAR` sin filtro 2,19 / 2,51 / 2,37 s (media 2,36 s) para 100.000 filas; con filtro `COD-00100` 0,02 s para 20 filas. `FN_TOTAL_POR_CODIGO` se ejecuta 100.000 veces por recorrido (~2 buffers cada una). Plan sin filtro: full scan 0,03 s / 955 buffers, total 2,07 s / 206K buffers, `SORT ORDER BY` 13M en memoria. Plan con filtro: full scan de 955 buffers para 20 filas, `filter(UPPER(TRIM(CODIGO))=...)`, estima 1000 filas. Códigos no normalizados: 0. Índices: `PK_DATOS(ID)`, `UX_DATOS_COD_SEC(CODIGO, SECUENCIA)`, ninguno sobre `FECHARECEPCION`. Para leer `V$SQL` el usuario ejecutó `GRANT SELECT_CATALOG_ROLE TO prueba` como SYSTEM en FREEPDB1 (solo local, no va en los scripts de entrega).
- Fase 1 hecha: `sql/01_corregir_sp_listar.sql` (`SP_LISTAR` con `COUNT(*) OVER (PARTITION BY CODIGO)`, filtro normalizando solo el parámetro con dos `OPEN` separados, orden `FECHARECEPCION DESC, ID DESC`; `FN_TOTAL_POR_CODIGO` sin cambios). Mediciones "después" (`sql/02_medicion_despues.sql`): sin filtro 0,39 / 0,25 / 0,22 s (media 0,29 s, antes 2,36 s, ~8x), 955 buffers (antes 206K), 0 llamadas a la función; con filtro <0,01 s, 3 buffers (antes 995), `INDEX RANGE SCAN` sobre `UX_DATOS_COD_SEC`, estimación 20 = real. Verificado: 100.000 filas, 0 totales distintos de `FN_TOTAL_POR_CODIGO`, 0 filas fuera de orden, filtro con `'  cod-00100 '` devuelve las mismas 20 filas. Sin índice sobre `FECHARECEPCION` por ahora (el sort de 100.000 filas tarda 0,19 s en memoria).
- Fase 2 hecha: `sql/03_paginado_y_descripcion.sql` (spec y body completos de `PKG_DATOS`; reemplaza a `01_corregir_sp_listar.sql`) y `sql/04_medicion_fase2.sql`. Verificado: páginas 1, 2, 2500 y 5000 idénticas a las filas de `SP_LISTAR` (ID y `TOTAL_CODIGO`), total 100.000, página 5001 vacía; `SP_ACTUALIZAR_DESCRIPCION` con texto, con NULL, ID inexistente (-20001), 321 caracteres (ORA-12899) y otras columnas intactas. Tiempos por página: 1 = 0,02-0,03 s; 2500 = 0,13-0,18 s; 5000 = 0,24-0,29 s. Plan: `WINDOW SORT PUSHED RANK` (top-N en memoria, 12 KB en página 1), `TOTAL_CODIGO` con 20 `INDEX RANGE SCAN` (22 buffers), total con `INDEX FAST FULL SCAN` de `PK_DATOS` (250 buffers, 0,01 s). Decisión: NO crear índice sobre `FECHARECEPCION` (página 1 ya en 0,02 s; un índice encarece cada escritura para mejorar solo las páginas profundas). Mejora posible para el README: índice `(FECHARECEPCION DESC, ID DESC)` o paginación por cursor (keyset) si la tabla crece.
- Fase 3 (partes 1 a 3): API con `GET /api/datos` (paginado de a 20, página 1 a 107.374.182), `GET /api/datos/{id}`, `POST`, `PATCH /{id}` y `DELETE /{id}`. ODP.NET con `BindByName` y cursor `RefCursor`; `ManejadorExcepciones` (404 por ORA-20001, 409 por ORA-00001, 500 genérico). Probado contra la base real, con la tabla otra vez en 100.000 filas. Decisiones para el README: (a) `POST` normaliza el código (`Trim` y mayúsculas) para que coincida con el filtro y el conteo, que comparan la columna sin funciones; (b) `secuencia` >= 1, `peso` entre 0 y 999.999.999.999.999,9999 con hasta 4 decimales (si no, Oracle redondea en silencio), `descripcion` hasta 320 caracteres, fecha obligatoria y guardada con microsegundos (la respuesta vuelve a leer la fila, así que muestra lo guardado); (c) la respuesta del `POST` es 201 con `Location`; (d) `PATCH` rechaza campos desconocidos con `JsonUnmappedMemberHandling.Disallow` (400 antes de la base), exige que `descripcion` venga en el cuerpo (el `init` del setter distingue "no enviada" de "enviada con null") y trata `"` como null; responde 200 con el dato; (e) no hay `PUT`: el único cambio permitido es la descripción; (f) los mensajes automáticos de .NET (JSON mal formado, tipos) salen en inglés. Pendiente de la Fase 3: ninguna operación; falta el push.
- Fase 4 hecha: `sql/05_outbox.sql` (tabla `OUTBOX_NOTIFICACIONES`, horas en UTC con `SYS_EXTRACT_UTC` tras un fallo por zona horaria de sesión; `PKG_NOTIFICACIONES`) y `sql/06_prueba_outbox.sql`. API: `POST` inserta el dato y encola en una sola transacción si `peso > UmbralPeso` (100.64, configurable); `ProcesadorOutbox` (`BackgroundService`, cada 3 s, lote 20) envía, marca, reintenta con espera 5-300 s o descarta si el dato ya no existe. RabbitMQ con confirmaciones del broker, `QueueDeclarePassive`, mensaje `{"id":N}` `application/json` persistente. Zendesk: busca `external_id` antes de crear (idempotente). Bug encontrado: el mock HTTP/1.0 no acepta `Transfer-Encoding: chunked` (`PostAsJsonAsync`); se envía con `StringContent` (`Content-Length`). Verificado de extremo a extremo: pesos 150 y 100.6401 notifican, 50 y 100.64 no; outbox `ENVIADO`/`DESCARTADO` correctos. Sin probar aún: RabbitMQ o Zendesk caídos con el contenedor detenido (lo hace el usuario).
- Fases 5 a 7: Swagger en cualquier entorno (raíz redirige a `/swagger`), 415 declarado en `POST` y `PATCH`; `Dockerfile` multietapa probado por el usuario en la red `prueba-tecnica-backend_default`; 19 pruebas unitarias (validaciones, umbral, `ProcesadorOutbox`); README completo.
