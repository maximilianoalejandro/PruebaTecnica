# Prueba técnica: API REST .NET 8 sobre Oracle

API REST en .NET 8 que trabaja sobre la tabla `DATOS` a través del package `PKG_DATOS`. Incluye un listado paginado de a 20 registros, la actualización restringida a `Descripcion` y la notificación de pesos especiales a RabbitMQ y Zendesk.

| Tema | Elección |
|---|---|
| Estilo de API | Controladores (ASP.NET Core) |
| Acceso a datos | ADO.NET con ODP.NET (`Oracle.ManagedDataAccess.Core`) y procedimientos almacenados |
| Documentación | Swashbuckle (OpenAPI) y Swagger UI |
| Notificaciones | Patrón *outbox* en Oracle y un `BackgroundService` |

## Contenido

- [Cómo ejecutar](#cómo-ejecutar)
- [Endpoints](#endpoints)
- [Rendimiento de `SP_LISTAR`: diagnóstico y corrección](#rendimiento-de-sp_listar-diagnóstico-y-corrección)
- [Listado paginado](#listado-paginado)
- [Actualización restringida](#actualización-restringida)
- [Notificación de pesos especiales](#notificación-de-pesos-especiales)
- [Validaciones y códigos HTTP](#validaciones-y-códigos-http)
- [Otras decisiones](#otras-decisiones)
- [Pendiente](#pendiente)

## Cómo ejecutar

### Requisitos

- El entorno de la prueba levantado (`docker compose up -d`), con Oracle, RabbitMQ y Zendesk en estado `healthy`.
- .NET 8 SDK. `global.json` fija la versión 8.

### 1. Aplicar los scripts SQL

Ejecutar como el usuario `prueba` en `FREEPDB1`, en este orden. Ninguno modifica las filas de `DATOS`.

| Script | Qué hace |
|---|---|
| [`sql/03_paginado_y_descripcion.sql`](sql/03_paginado_y_descripcion.sql) | Recrea la especificación y el cuerpo de `PKG_DATOS`: `SP_LISTAR` corregido, `SP_LISTAR_PAGINADO` y `SP_ACTUALIZAR_DESCRIPCION`. |
| [`sql/05_outbox.sql`](sql/05_outbox.sql) | Crea la tabla `OUTBOX_NOTIFICACIONES`, su secuencia y el package `PKG_NOTIFICACIONES`. |

Con SQL\*Plus dentro del contenedor, desde la raíz de este repositorio:

```bash
docker exec -i prueba-oracle sqlplus -S prueba/prueba@//localhost/FREEPDB1 < sql/03_paginado_y_descripcion.sql
docker exec -i prueba-oracle sqlplus -S prueba/prueba@//localhost/FREEPDB1 < sql/05_outbox.sql
```

También se pueden abrir en SQL Developer y ejecutar con F5. `05_outbox.sql` crea objetos nuevos: si ya se ejecutó, falla con `ORA-00955` (el objeto ya existe) y no hace falta repetirlo.

El resto de los scripts de `sql/` sirven para el diagnóstico y las pruebas:

| Script | Uso |
|---|---|
| `00_diagnostico.sql` | Mediciones del `SP_LISTAR` original. Requiere `GRANT SELECT_CATALOG_ROLE TO prueba` (como `SYSTEM`) para leer `V$SQL`. |
| `01_corregir_sp_listar.sql` | Solo la corrección de `SP_LISTAR`. Queda incluida en `03`. |
| `02_medicion_despues.sql` | Mediciones del `SP_LISTAR` corregido y comprobación de que el resultado no cambia. |
| `04_medicion_fase2.sql` | Pruebas y mediciones de `SP_LISTAR_PAGINADO` y `SP_ACTUALIZAR_DESCRIPCION`. Termina con `ROLLBACK`. |
| `06_prueba_outbox.sql` | Pruebas de `PKG_NOTIFICACIONES`. Termina con `ROLLBACK`. |

### 2. Ejecutar la API

```bash
dotnet run --project src/PruebaTecnica.Api --launch-profile http
```

La API queda en `http://localhost:5271`. La raíz redirige a Swagger UI.

| Recurso | URL |
|---|---|
| Documento OpenAPI | <http://localhost:5271/swagger/v1/swagger.json> |
| Swagger UI | <http://localhost:5271/swagger> |

Swagger está disponible en cualquier entorno, no solo en Development. Sin `--launch-profile`, .NET usa el puerto 5000 (`http://localhost:5000/swagger`).

### Pruebas

```bash
dotnet test
```

Son pruebas unitarias con xUnit en `tests/PruebaTecnica.Tests` (19 casos). No necesitan Oracle, RabbitMQ ni Zendesk: usan dobles de prueba escritos a mano, en memoria.

| Archivo | Qué prueba |
|---|---|
| `ValidacionesTests.cs` | Peso con más de 4 decimales o negativo rechazado; normalización del código y de la descripción vacía; el `PATCH` rechaza cualquier campo distinto de `descripcion`, exige el campo y acepta `null`. |
| `NotificacionesTests.cs` | El `POST` notifica solo si el peso supera 100,64 (100,64 no, 100,6401 sí). El `ProcesadorOutbox` envía cada destino a su cliente, registra el fallo de uno sin bloquear al otro y descarta la notificación si el dato ya no existe. |

`ProcesadorOutbox.ProcesarLoteAsync` es `internal`, visible para el proyecto de pruebas con `InternalsVisibleTo`, para probar un lote sin esperar al temporizador.

### Ejecutar con Docker (opcional)

El `Dockerfile` compila con `dotnet/sdk:8.0` y ejecuta con `dotnet/aspnet:8.0`, con un usuario sin privilegios. Dentro del contenedor, la API escucha en el puerto 8080.

```bash
docker build -t prueba-tecnica-api .

docker run --rm -p 8080:8080 \
  --network prueba-tecnica-backend_default \
  -e ConnectionStrings__Oracle="User Id=prueba;Password=prueba;Data Source=oracle:1521/FREEPDB1" \
  -e RabbitMq__Host=rabbitmq \
  -e Zendesk__UrlBase=http://zendesk:80 \
  prueba-tecnica-api
```

El contenedor se une a la red del `docker-compose` del entorno (`prueba-tecnica-backend_default`) y llega a los servicios por su nombre (`oracle`, `rabbitmq`, `zendesk`). Dentro de un contenedor, `localhost` es el propio contenedor, por eso se sobrescriben las tres direcciones. El mock de Zendesk escucha en el puerto 80 dentro de la red; el 8084 es solo el puerto publicado en el equipo.

Con eso, Swagger queda en <http://localhost:8080/swagger>.

### Configuración

Todo se lee de `src/PruebaTecnica.Api/appsettings.json`, con los valores del entorno de la prueba. Cualquier valor se puede sobrescribir con variables de entorno, usando `__` como separador.

| Sección | Valores | Variable de entorno de ejemplo |
|---|---|---|
| `ConnectionStrings:Oracle` | Cadena de conexión ODP.NET | `ConnectionStrings__Oracle` |
| `RabbitMq` | `Host`, `Puerto`, `Usuario`, `Clave`, `VirtualHost`, `Cola` | `RabbitMq__Host` |
| `Zendesk` | `UrlBase`, `Correo`, `ApiKey` | `Zendesk__ApiKey` |
| `Notificaciones` | `UmbralPeso` (100,64), `IntervaloSegundos` (3), `LoteMaximo` (20) | `Notificaciones__UmbralPeso` |

Las secciones `RabbitMq`, `Zendesk` y `Notificaciones` se validan al arrancar: si falta un valor obligatorio, la API no inicia y el mensaje indica cuál. Las credenciales del archivo son las de prueba del enunciado. En un entorno real irían en variables de entorno o en un gestor de secretos.

## Endpoints

| Método y ruta | Qué hace | Códigos |
|---|---|---|
| `GET /api/datos?pagina=N` | Página N del listado, de a 20, del más reciente al más antiguo | 200, 400, 500 |
| `GET /api/datos/{id}` | Un dato por ID | 200, 400, 404, 500 |
| `POST /api/datos` | Crea un dato. Responde con el ID generado y el encabezado `Location` | 201, 400, 409, 415, 500 |
| `PATCH /api/datos/{id}` | Cambia solo la descripción | 200, 400, 404, 415, 500 |
| `DELETE /api/datos/{id}` | Elimina un dato | 204, 400, 404, 500 |

Todos los códigos están declarados en el documento OpenAPI con `[ProducesResponseType]`, y los comentarios XML de controladores, acciones y DTOs aparecen en él. Los errores se devuelven como `ProblemDetails` (RFC 9457).

Ejemplo de creación:

```bash
curl -i -X POST http://localhost:5271/api/datos \
  -H "Content-Type: application/json" \
  -d '{"codigo":"COD-90001","secuencia":1,"fechaRecepcion":"2026-12-10T10:00:00","peso":150.25,"descripcion":"Recepción en bodega"}'
```

## Rendimiento de `SP_LISTAR`: diagnóstico y corrección

### Cómo se diagnosticó

Con [`sql/00_diagnostico.sql`](sql/00_diagnostico.sql), en tres mediciones:

1. **Tiempo de recorrer todo el cursor** de `SP_LISTAR`, sin filtro y con filtro, desde PL/SQL con `BULK COLLECT`.
2. **Ejecuciones de la consulta de `FN_TOTAL_POR_CODIGO`**, leídas de `V$SQL`.
3. **Plan real** de la consulta, con el hint `GATHER_PLAN_STATISTICS` y `DBMS_XPLAN.DISPLAY_CURSOR(..., 'ALLSTATS LAST')`, que muestra filas reales, tiempo y bloques leídos por operación.

### Problemas encontrados

```sql
SELECT d.ID, ..., FN_TOTAL_POR_CODIGO(d.CODIGO) AS TOTAL_CODIGO
  FROM DATOS d
 WHERE (p_codigo IS NULL OR UPPER(TRIM(d.CODIGO)) = UPPER(TRIM(p_codigo)))
 ORDER BY TO_CHAR(d.FECHARECEPCION, 'YYYYMMDDHH24MISSFF6') DESC;
```

1. **Una función PL/SQL por fila.** `FN_TOTAL_POR_CODIGO` ejecuta su propio `SELECT COUNT(*)` por cada fila devuelta. `V$SQL` mostró **100.000 ejecuciones por recorrido completo**, con unos 2 bloques leídos cada una, además de un cambio de contexto entre SQL y PL/SQL en cada llamada. El plan sin filtro leía **206.000 bloques**, cuando la tabla completa ocupa 955.
2. **Una función sobre la columna en el `WHERE`.** `UPPER(TRIM(d.CODIGO))` impide usar el índice `UX_DATOS_COD_SEC (CODIGO, SECUENCIA)`. Con filtro, el plan hacía `TABLE ACCESS FULL` de 955 bloques para devolver 20 filas, con `filter(UPPER(TRIM("D"."CODIGO"))='COD-00100')`. El optimizador estimaba 1.000 filas y salieron 20.
3. **Orden por texto.** `ORDER BY TO_CHAR(...)` convierte cada fecha a texto antes de ordenar.
4. **Orden sin desempate.** Dos filas con la misma fecha pueden salir en cualquier orden, y eso hace que una paginación repita o pierda filas entre páginas.

### Corrección

Script: [`sql/01_corregir_sp_listar.sql`](sql/01_corregir_sp_listar.sql), incluido también en `03`.

```sql
v_codigo := UPPER(TRIM(p_codigo));   -- se normaliza el parámetro, una sola vez

IF v_codigo IS NULL THEN
    OPEN p_cursor FOR
        SELECT d.ID, ..., COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         ORDER BY d.FECHARECEPCION DESC, d.ID DESC;
ELSE
    OPEN p_cursor FOR
        SELECT d.ID, ..., COUNT(*) OVER (PARTITION BY d.CODIGO) AS TOTAL_CODIGO
          FROM DATOS d
         WHERE d.CODIGO = v_codigo
         ORDER BY d.FECHARECEPCION DESC, d.ID DESC;
END IF;
```

| Problema | Corrección | Por qué lo resuelve |
|---|---|---|
| 1. Función por fila | `COUNT(*) OVER (PARTITION BY d.CODIGO)` | Una función de ventana calcula todos los totales en una sola pasada por la tabla, sin consultas extra ni saltos a PL/SQL. |
| 2. Función sobre la columna | Se normaliza el **parámetro** y se compara `d.CODIGO = v_codigo` | La columna queda sin funciones y el optimizador puede usar `UX_DATOS_COD_SEC`. |
| 3. Orden por texto | `ORDER BY d.FECHARECEPCION DESC` | Se ordena por el `TIMESTAMP` directamente. |
| 4. Sin desempate | `, d.ID DESC` | `ID` es único, así que el orden queda determinista. |

**Por qué dos `OPEN` separados con un `IF`.** El original usaba `WHERE (p_codigo IS NULL OR col = p_codigo)`. Con ese `OR`, Oracle prepara un único plan que tiene que servir para los dos casos, y en la práctica no usa el índice por `CODIGO`. Con un `IF`, cada consulta tiene su propio plan: sin filtro, un recorrido completo, y con filtro, un acceso por índice. El comportamiento para quien llama no cambia: `NULL` lista todo y un código filtra.

**Por qué normalizar solo el parámetro no cambia el resultado.** El filtro original ignoraba mayúsculas y espacios en ambos lados. El nuevo solo lo hace en el parámetro, y eso es equivalente si los códigos guardados ya están normalizados. Se comprobó: `SELECT COUNT(*) FROM DATOS WHERE CODIGO <> UPPER(TRIM(CODIGO))` devuelve 0. La API guarda los códigos nuevos normalizados (`Trim` y mayúsculas) para mantener esa condición.

**Inconsistencia corregida.** En el original, el filtro ignoraba mayúsculas y espacios, pero `FN_TOTAL_POR_CODIGO` contaba por el valor exacto. Con datos no normalizados, el total podía no corresponder a las filas filtradas. Ahora filtro y total usan el mismo criterio.

**Diferencia menor.** Un código de solo espacios ahora equivale a "sin filtro", porque `TRIM` lo convierte en `NULL`. El original devolvía 0 filas. La API no expone el filtro por código, así que no afecta a los endpoints.

`FN_TOTAL_POR_CODIGO` se conserva sin cambios, porque forma parte de la especificación del package. `SP_LISTAR` ya no la usa.

### Resultados

Medido con [`sql/02_medicion_despues.sql`](sql/02_medicion_despues.sql), en el mismo entorno:

| Medición | Antes | Después |
|---|---|---|
| Sin filtro, 100.000 filas (3 corridas) | 2,19 / 2,51 / 2,37 s (media 2,36 s) | 0,39 / 0,25 / 0,22 s (media 0,29 s) |
| Bloques leídos sin filtro | 206.000 | 955 |
| Llamadas a `FN_TOTAL_POR_CODIGO` | 100.000 por recorrido | 0 |
| Con filtro (`COD-00100`, 20 filas) | 0,02 s | menos de 0,01 s |
| Bloques leídos con filtro | 995 | 3 |
| Acceso con filtro | `TABLE ACCESS FULL` | `INDEX RANGE SCAN` sobre `UX_DATOS_COD_SEC` |
| Filas estimadas con filtro | 1.000 (reales: 20) | 20 (reales: 20) |

Sin filtro, la consulta es unas 8 veces más rápida. El mismo script verifica que el resultado no cambió: las 100.000 filas tienen el mismo `TOTAL_CODIGO` que daba `FN_TOTAL_POR_CODIGO`, ninguna está fuera de orden, y `'  cod-00100 '` devuelve las mismas 20 filas que `'COD-00100'`.

**Sin índice sobre `FECHARECEPCION`.** Se evaluó y no se creó. El orden de las 100.000 filas tarda 0,19 s en memoria, sin usar disco temporal. Un índice extra encarecería cada inserción para mejorar un caso que ya es rápido.

## Listado paginado

`GET /api/datos?pagina=N` llama a `PKG_DATOS.SP_LISTAR_PAGINADO(p_pagina, p_tamano, p_total OUT, p_cursor OUT)`, un procedimiento nuevo.

```json
{
  "items": [ { "id": 51275, "codigo": "COD-02564", "secuencia": 15, "fechaRecepcion": "2026-10-31T23:53:19.264155",
               "peso": 159.0104, "descripcion": "Recepción parcial; falta documentación (lote 51275)",
               "totalCodigo": 20 }, "... 19 más" ],
  "pagina": 1,
  "tamanoPagina": 20,
  "totalRegistros": 100000,
  "totalPaginas": 5000
}
```

- **Mismos datos que `SP_LISTAR`.** Mismas columnas, incluido `TOTAL_CODIGO`, y mismo orden. `04_medicion_fase2.sql` compara las páginas 1, 2, 2500 y 5000 con las filas correspondientes de `SP_LISTAR` y encuentra 0 diferencias.
- **Tamaño fijo.** El 20 es una constante en la API y el cliente no lo puede cambiar.
- **Página por defecto.** Sin `pagina`, se devuelve la 1.
- **Página fuera de rango.** Una página posterior a la última responde **200** con la lista vacía y los totales, para que el cliente sepa cuántas páginas hay. No es un error: la petición es válida y no hay registros en esa posición.
- **Página no válida.** `0`, un negativo o un valor no numérico responden **400**. El máximo es 107.374.182, porque la base calcula `(pagina - 1) * 20` como entero de 32 bits y una página mayor desbordaría el cálculo.
- **Total de páginas.** Es la división entera redondeada hacia arriba: `(total + 19) / 20`.

**Por qué `TOTAL_CODIGO` se calcula con una subconsulta y no con la función de ventana.**

```sql
SELECT p.*, (SELECT COUNT(*) FROM DATOS t WHERE t.CODIGO = p.CODIGO) AS TOTAL_CODIGO
  FROM (SELECT ... FROM DATOS d
         ORDER BY d.FECHARECEPCION DESC, d.ID DESC
        OFFSET :desplazamiento ROWS FETCH NEXT :tamano ROWS ONLY) p
 ORDER BY p.FECHARECEPCION DESC, p.ID DESC;
```

Oracle calcula las funciones de ventana **antes** de `OFFSET ... FETCH`. Con `COUNT(*) OVER (PARTITION BY CODIGO)` en la consulta de la página, se calcularía el total de las 100.000 filas en cada petición para descartar después 99.980. La subconsulta está fuera de la vista que corta la página, así que solo se ejecuta para las 20 filas que se devuelven. El plan lo confirma: `Starts = 20`, `INDEX RANGE SCAN` sobre `UX_DATOS_COD_SEC` y 22 bloques en total.

No repite el problema de `SP_LISTAR`: allí eran 100.000 llamadas a una función PL/SQL, y aquí son 20 subconsultas SQL. El criterio es este: si se devuelven muchas filas, conviene la función de ventana, y si se devuelve un trozo pequeño, la subconsulta después del corte.

| Página | Tiempo (3 corridas) |
|---|---|
| 1 | 0,02-0,03 s |
| 2500 | 0,13-0,18 s |
| 5000 | 0,24-0,29 s |

Las páginas profundas tardan más por el coste propio de `OFFSET`: Oracle ordena y descarta las filas anteriores. El plan usa `WINDOW SORT PUSHED RANK`, que en la página 1 guarda solo las 20 mejores filas, con 12 KB de memoria. El total de registros sale de un `COUNT(*)` con `INDEX FAST FULL SCAN` sobre `PK_DATOS` (250 bloques, 0,01 s).

## Actualización restringida

`PATCH /api/datos/{id}` con `{"descripcion": "..."}`.

- **Solo `descripcion`.** El DTO tiene `[JsonUnmappedMemberHandling(Disallow)]`: un cuerpo con cualquier otro campo (`peso`, `codigo`, `id`...) falla al deserializarse y responde **400** antes de llegar al controlador. La petición nunca llega a la base.
- **El campo es obligatorio.** `{}` responde 400. El DTO distingue "no enviado" de "enviado con `null`" con un `init` que marca la propiedad como indicada.
- **Borrar.** `{"descripcion": null}` y `{"descripcion": ""}` borran la descripción. Oracle guarda la cadena vacía como `NULL`.
- **Longitud.** Hasta 320 caracteres. 321 responde 400.
- **Respuesta.** 200 con el dato actualizado. No hay `PUT`, porque la descripción es lo único que se puede cambiar.

**`SP_ACTUALIZAR_DESCRIPCION`, un procedimiento nuevo.** El enunciado no lo pide. Se agregó porque `SP_ACTUALIZAR` reescribe las cinco columnas, y usarlo desde la API exigiría leer el registro y reenviar los otros cuatro valores. Eso implica dos consultas y una condición de carrera: un cambio hecho por otro proceso entre la lectura y la escritura quedaría pisado. Con un `UPDATE` que solo toca `DESCRIPCION`, ningún otro campo puede cambiar. Lanza `-20001` si el ID no existe, igual que `SP_ACTUALIZAR`.

## Notificación de pesos especiales

Al **crear** un dato con `Peso > 100,64` (estricto, comparado como `decimal`), la API publica `{"id": N}` en la cola `pesos_especiales` y crea un ticket en Zendesk con `external_id = datos-{id}`. Las actualizaciones no notifican.

### Diseño: patrón outbox

La base de datos y los servicios externos no comparten una transacción. Si la API avisara directamente después de guardar, un fallo en RabbitMQ o Zendesk perdería el aviso. Si avisara antes de guardar, podría notificar un dato que luego no se guarda.

```
POST /api/datos
  └─ una transacción en Oracle
       ├─ PKG_DATOS.SP_INSERTAR              guarda el dato
       └─ PKG_NOTIFICACIONES.SP_ENCOLAR      anota 2 filas en OUTBOX_NOTIFICACIONES (RABBITMQ y ZENDESK)
  └─ COMMIT y responde 201                    sin esperar a los servicios externos

ProcesadorOutbox (BackgroundService, cada 3 s)
  └─ SP_TOMAR_PENDIENTES                      filas PENDIENTE cuya hora de reintento ya llegó
       ├─ RABBITMQ: publica {"id": N}, persistente, y espera la confirmación del broker
       └─ ZENDESK:  busca external_id datos-N y, si no existe, crea el ticket
  └─ éxito: SP_MARCAR_ENVIADO.  Fallo: SP_REGISTRAR_FALLO (reintento con espera creciente)
```

- **Solo se notifica lo guardado.** El dato y sus notificaciones se confirman en la misma transacción. Si el `INSERT` falla (por ejemplo, un código y una secuencia repetidos), no queda nada.
- **Una fila por destino.** Cada destino tiene su propio estado y sus reintentos. Si Zendesk falla y RabbitMQ no, solo se reintenta Zendesk.
- **Dato borrado antes de notificar.** El servicio lee el dato antes de enviar. Si ya no existe, la notificación pasa a `DESCARTADO`.

### Qué pasa si RabbitMQ o Zendesk no están disponibles

- **El `POST` no se ve afectado.** Responde 201 igual, porque solo escribe en Oracle.
- **El aviso no se pierde.** Queda `PENDIENTE` en `OUTBOX_NOTIFICACIONES`, en la base, así que sobrevive a un reinicio de la API.
- **Se reintenta con espera creciente.** 5, 10, 20, 40... segundos, con un tope de 300 s, sin límite de intentos. El último error queda en `ULTIMO_ERROR`. Cuando el servicio vuelve, la notificación sale en el siguiente intento.
- **Si la base de datos no responde,** el servicio registra el error y vuelve a revisar en el siguiente ciclo. No se detiene.
- **Tiempos máximos.** La conexión a RabbitMQ y las llamadas a Zendesk tienen un límite de 5 y 10 s, para que un servicio colgado no bloquee el envío del resto.

Consulta para ver el estado:

```sql
SELECT ID, DATO_ID, DESTINO, ESTADO, INTENTOS, PROXIMO_INTENTO, ULTIMO_ERROR
  FROM OUTBOX_NOTIFICACIONES ORDER BY ID DESC;
```

### Entregas duplicadas

Si la API se cae justo después de enviar y antes de marcar la fila como `ENVIADO`, el envío se repite en el siguiente intento.

- **Zendesk no duplica.** Antes de crear, busca un ticket con `external_id = datos-{id}`. Si existe, da el envío por hecho.
- **RabbitMQ puede recibir el mensaje dos veces** (entrega *al menos una vez*). El mensaje lleva el ID del dato, así que quien lo consuma puede ignorar los repetidos.

### Detalles

- **RabbitMQ.** Se usan confirmaciones del publicador, así que `BasicPublishAsync` espera a que el broker acepte el mensaje. Antes de publicar se verifica que la cola existe con `QueueDeclarePassive`, porque el exchange por defecto descarta en silencio un mensaje sin cola. La conexión y el canal se reutilizan, y se vuelven a abrir si se pierden.
- **Zendesk.** La autenticación es Basic con `correo/token:apiKey`, leída de la configuración. El asunto incluye el ID, el código y el peso. El comentario lleva el código, la secuencia, el peso y la fecha de recepción.
- **Compatibilidad con el mock.** El mock de Zendesk es un servidor HTTP/1.0 y cierra la conexión sin responder si el cuerpo llega con `Transfer-Encoding: chunked`, que es lo que usa `PostAsJsonAsync`. El cliente serializa el cuerpo completo antes de enviarlo, para que vaya con `Content-Length`.
- **Horas en UTC.** La tabla de outbox guarda y compara las horas con `SYS_EXTRACT_UTC(SYSTIMESTAMP)`. Al mezclar `TIMESTAMP` con `SYSTIMESTAMP`, Oracle convierte usando la zona horaria de la sesión, y una versión anterior del script no encontraba ninguna notificación pendiente porque el servidor y la sesión estaban en zonas distintas.
- **Sin clave foránea a `DATOS`.** Es a propósito: si el dato se borra, la notificación tiene que poder descartarse.

Se probó de extremo a extremo contra el entorno: los pesos 150 y 100,6401 publicaron el mensaje y crearon el ticket, mientras que 100,64 y 50 no generaron nada.

## Validaciones y códigos HTTP

### Creación (`POST`)

| Campo | Regla |
|---|---|
| `codigo` | Obligatorio, hasta 32 caracteres. Se guarda sin espacios sobrantes y en mayúsculas. |
| `secuencia` | Obligatoria, entero mayor o igual a 1. |
| `fechaRecepcion` | Obligatoria. Se guarda con microsegundos (precisión de `TIMESTAMP`). |
| `peso` | Obligatorio, entre 0 y 999.999.999.999.999,9999, con hasta 4 decimales. |
| `descripcion` | Opcional, hasta 320 caracteres. La cadena vacía se guarda como `NULL`. |

Supuestos propios, porque el enunciado no los define: la secuencia empieza en 1 y el peso no es negativo. La carga inicial cumple ambos (secuencias de 1 a 20 y pesos de 0 a 200). Un peso con más de 4 decimales se rechaza porque, si no, Oracle lo redondearía en silencio y se guardaría otro valor.

La secuencia la envía el cliente: la API no la calcula. Solo el `ID` es automático (`SEQ_DATOS`).

La respuesta del `POST` vuelve a leer el registro, así que muestra lo que quedó guardado (por ejemplo, la fecha redondeada a microsegundos).

### Mapeo de errores

| Origen | HTTP |
|---|---|
| Validación de entrada, JSON mal formado o campo no permitido en `PATCH` | 400 |
| Cursor vacío en `SP_OBTENER` u `ORA-20001` (el ID no existe) | 404 |
| `ORA-00001` (código y secuencia repetidos) | 409 |
| `POST` o `PATCH` sin `Content-Type: application/json` | 415 |
| Cualquier otro error | 500, con un mensaje genérico |

Los errores de Oracle se traducen en un único `IExceptionHandler` (`Errors/ManejadorExcepciones.cs`). En un 500, el cliente recibe un texto genérico y el detalle queda solo en el log.

## Otras decisiones

- **ADO.NET con ODP.NET en vez de un ORM.** Todo pasa por procedimientos con `SYS_REFCURSOR` y parámetros `OUT`, que se manejan directamente con `OracleCommand`. Los parámetros se asocian por nombre (`BindByName = true`), porque ODP.NET los asocia por posición por defecto y un cambio de orden fallaría en silencio.
- **Conexiones.** Cada operación abre y cierra su conexión. ODP.NET mantiene un pool, así que el coste es bajo.
- **Capas.** El controlador no conoce Oracle y el repositorio no conoce HTTP. Los DTOs de entrada y salida están separados de los modelos de la base.
- **HTTP sin redirección a HTTPS.** La API corre en `http://localhost:5271`, en el mismo entorno local que los demás servicios. En producción iría detrás de un proxy con TLS.
- **Zonas horarias de los datos.** `FECHARECEPCION` es `TIMESTAMP` sin zona horaria. La API la guarda y la devuelve tal como llega, sin convertir.
- **Mensajes automáticos de .NET.** Los mensajes de validación propios están en español. Los que genera ASP.NET Core para JSON mal formado o tipos inválidos salen en inglés.

## Pendiente

- **Pruebas de integración.** Las pruebas actuales son unitarias. Faltan pruebas de los endpoints completos con `WebApplicationFactory` contra el entorno de Docker, que cubrirían también el mapeo de `ORA-20001` y `ORA-00001` a 404 y 409. Ese mapeo no tiene prueba unitaria porque `OracleException` no tiene un constructor público; se probó manualmente contra la base.
- **Paginación profunda.** Si la tabla creciera mucho, la paginación por cursor (*keyset*: "las 20 filas anteriores a esta fecha e ID") evitaría el coste de `OFFSET`, con un índice sobre `(FECHARECEPCION DESC, ID DESC)`.
- **Varias instancias de la API.** `SP_TOMAR_PENDIENTES` asume un único servicio de envío. Con varias instancias habría que reservar las filas con `SELECT ... FOR UPDATE SKIP LOCKED` para que dos instancias no envíen la misma notificación.
- **Límite de reintentos.** Hoy se reintenta sin fin. En producción convendría un máximo, con alerta y un estado para revisión manual.
- **Limpieza del outbox.** Las filas `ENVIADO` y `DESCARTADO` se acumulan. Un trabajo periódico podría borrar las antiguas.
