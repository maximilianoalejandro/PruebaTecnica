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
| 1 | Diagnóstico y corrección de `SP_LISTAR`, con mediciones antes y después | 2 | Pendiente |
| 2 | `SP_LISTAR_PAGINADO` y `SP_ACTUALIZAR_DESCRIPCION` | 3, 8 | Pendiente |
| 3 | API: CRUD, paginación, actualización restringida, validaciones, códigos HTTP y ProblemDetails | 1, 3, 4, 8, 9 | Pendiente |
| 4 | Notificación de pesos especiales: outbox, RabbitMQ y Zendesk idempotente por `external_id` | 7 | Pendiente |
| 5 | Comentarios XML, OpenAPI y Swagger UI con todos los códigos declarados | 5, 6 | Pendiente |
| 6 | Extras: pruebas y `Dockerfile` | Extras | Pendiente |
| 7 | README y prueba desde cero | Entregables | Pendiente |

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
- **GitHub:** el usuario creará un repositorio **privado y vacío** (sin README, `.gitignore` ni licencia) y enviará la URL. Entonces: configurar `origin`, mostrar qué se sube y hacer push. Después, un push al cerrar cada fase.
- **Fase 1:** preparar `sql/00_diagnostico.sql` para que el usuario lo ejecute en SQL Developer (conexión `PruebaTecnica`). Debe medir el tiempo de recorrer todo el cursor de `SP_LISTAR`, cuántas veces se ejecuta la consulta de `FN_TOTAL_POR_CODIGO` y el plan real con y sin filtro (`DBMS_XPLAN.DISPLAY_CURSOR`). Los resultados son el "antes" del README.

### Forma de trabajo acordada
- Responder en español y explicar paso a paso: el usuario quiere entender cada pieza para poder defenderla en la entrevista. Viene de SQL Server y .NET; conviene comparar con T-SQL cuando ayude.
- El usuario maneja Docker él mismo (levantar, detener, `down -v`). Darle los comandos explicados, no ejecutarlos.
- Las mediciones en la base las ejecuta el usuario en SQL Developer; se le preparan los scripts.
- Cuando pida un plan o pregunte algo, no ejecutar cambios hasta que confirme.
- Commit al cerrar cada fase y actualizar este archivo ("Fases" y "Registro de avance").

## Registro de avance
- Fase 0: repositorio creado, `global.json` con .NET 8, solución con `PruebaTecnica.Api` (plantilla webapi con controladores y Swashbuckle) y `PruebaTecnica.Tests` (xUnit). Se quitó el ejemplo WeatherForecast.
