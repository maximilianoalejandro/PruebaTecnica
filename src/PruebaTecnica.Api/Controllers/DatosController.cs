using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Dtos;
using PruebaTecnica.Api.Notificaciones;

namespace PruebaTecnica.Api.Controllers;

/// <summary>Operaciones sobre los datos recibidos.</summary>
[ApiController]
[Route("api/datos")]
[Produces("application/json")]
public sealed class DatosController(
    IDatosRepository repositorio,
    IOptions<NotificacionesOptions> notificaciones) : ControllerBase
{
    /// <summary>Cantidad fija de registros por pagina.</summary>
    private const int TamanoPagina = 20;

    /// <summary>
    /// Pagina mas alta aceptada. Con paginas mayores, el calculo del desplazamiento en la
    /// base (pagina - 1) * 20 se saldria del rango de un entero de 32 bits.
    /// </summary>
    private const int PaginaMaxima = int.MaxValue / TamanoPagina;

    /// <summary>Lista los datos, del mas reciente al mas antiguo, de a 20 por pagina.</summary>
    /// <remarks>
    /// Devuelve los mismos datos que el listado completo, incluida la columna
    /// <c>totalCodigo</c>. Una pagina posterior a la ultima responde 200 con la lista vacia.
    /// </remarks>
    /// <param name="pagina">Numero de pagina, desde 1. Si no se indica, se usa la 1.</param>
    /// <param name="ct">Cancela la consulta si el cliente cierra la conexion.</param>
    /// <response code="200">La pagina solicitada, con los totales para paginar.</response>
    /// <response code="400">El numero de pagina no es valido.</response>
    /// <response code="500">Error inesperado.</response>
    [HttpGet]
    [ProducesResponseType<PaginaResponse<DatoListadoResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<PaginaResponse<DatoListadoResponse>>> Listar(
        [FromQuery]
        [Range(1, PaginaMaxima, ErrorMessage = "La pagina debe ser un numero entre 1 y 107374182.")]
        int pagina = 1,
        CancellationToken ct = default)
    {
        var resultado = await repositorio.ListarPaginadoAsync(pagina, TamanoPagina, ct);

        // Division entera redondeada hacia arriba: 100.000 registros / 20 = 5.000 paginas.
        var totalPaginas = (resultado.TotalRegistros + TamanoPagina - 1) / TamanoPagina;

        return new PaginaResponse<DatoListadoResponse>(
            resultado.Items.Select(DatoListadoResponse.Desde).ToList(),
            pagina,
            TamanoPagina,
            resultado.TotalRegistros,
            totalPaginas);
    }

    /// <summary>Consulta un dato por su ID.</summary>
    /// <param name="id">Identificador del dato.</param>
    /// <param name="ct">Cancela la consulta si el cliente cierra la conexion.</param>
    /// <response code="200">El dato solicitado.</response>
    /// <response code="400">El ID no es un numero valido.</response>
    /// <response code="404">No existe un dato con ese ID.</response>
    /// <response code="500">Error inesperado.</response>
    [HttpGet("{id}")]
    [ProducesResponseType<DatoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<DatoResponse>> Obtener(long id, CancellationToken ct)
    {
        var dato = await repositorio.ObtenerAsync(id, ct);
        return dato is null ? NoEncontrado(id) : DatoResponse.Desde(dato);
    }

    /// <summary>Crea un dato.</summary>
    /// <remarks>
    /// Si el peso es mayor que 100,64, ademas se envia un aviso a RabbitMQ y se crea un ticket en
    /// Zendesk, en segundo plano: si alguno no esta disponible, se reintenta y la respuesta no cambia.
    /// El codigo se guarda sin espacios sobrantes y en mayusculas. La respuesta incluye el
    /// ID generado por la secuencia y el encabezado <c>Location</c> con la direccion del dato.
    /// </remarks>
    /// <param name="peticion">Datos del nuevo registro.</param>
    /// <param name="ct">Cancela la operacion si el cliente cierra la conexion.</param>
    /// <response code="201">El dato creado, con su ID.</response>
    /// <response code="400">Algun campo falta o no es valido.</response>
    /// <response code="409">Ya existe un dato con el mismo codigo y la misma secuencia.</response>
    /// <response code="415">El cuerpo no se envio como application/json.</response>
    /// <response code="500">Error inesperado.</response>
    [HttpPost]
    [ProducesResponseType<DatoResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<DatoResponse>> Crear(
        [FromBody] CrearDatoRequest peticion, CancellationToken ct)
    {
        var nuevo = peticion.ANuevoDato();

        // Peso especial: estrictamente mayor que el umbral (100,64), comparado como decimal.
        // El aviso a RabbitMQ y Zendesk no se envia aqui: se anota junto con el dato y lo
        // envia un servicio en segundo plano, asi que este endpoint no depende de ellos.
        var notificar = nuevo.Peso > notificaciones.Value.UmbralPeso;
        var id = await repositorio.InsertarAsync(nuevo, notificar, ct);

        // Se vuelve a leer para responder con lo que quedo guardado (por ejemplo, la fecha
        // con la precision de la columna), no con lo que llego en la peticion.
        var creado = await repositorio.ObtenerAsync(id, ct);
        return CreatedAtAction(nameof(Obtener), new { id }, DatoResponse.Desde(creado!));
    }

    /// <summary>Actualiza la descripcion de un dato.</summary>
    /// <remarks>
    /// La descripcion es lo unico que se puede modificar. El cuerpo debe incluir
    /// <c>descripcion</c>; con <c>null</c> se borra. Si trae cualquier otro campo, la
    /// peticion se rechaza con 400 y no llega a la base de datos.
    /// </remarks>
    /// <param name="id">Identificador del dato.</param>
    /// <param name="peticion">La nueva descripcion.</param>
    /// <param name="ct">Cancela la operacion si el cliente cierra la conexion.</param>
    /// <response code="200">El dato con la descripcion actualizada.</response>
    /// <response code="400">Falta la descripcion, es demasiado larga o el cuerpo trae otros campos.</response>
    /// <response code="404">No existe un dato con ese ID.</response>
    /// <response code="415">El cuerpo no se envio como application/json.</response>
    /// <response code="500">Error inesperado.</response>
    [HttpPatch("{id}")]
    [ProducesResponseType<DatoResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<DatoResponse>> ActualizarDescripcion(
        long id, [FromBody] ActualizarDescripcionRequest peticion, CancellationToken ct)
    {
        // Si el ID no existe, el procedimiento lanza ORA-20001 y el manejador de errores
        // lo convierte en 404.
        await repositorio.ActualizarDescripcionAsync(id, peticion.DescripcionNormalizada, ct);

        var dato = await repositorio.ObtenerAsync(id, ct);
        return dato is null ? NoEncontrado(id) : DatoResponse.Desde(dato);
    }

    /// <summary>Elimina un dato.</summary>
    /// <param name="id">Identificador del dato.</param>
    /// <param name="ct">Cancela la operacion si el cliente cierra la conexion.</param>
    /// <response code="204">El dato fue eliminado.</response>
    /// <response code="400">El ID no es un numero valido.</response>
    /// <response code="404">No existe un dato con ese ID.</response>
    /// <response code="500">Error inesperado.</response>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Eliminar(long id, CancellationToken ct)
    {
        await repositorio.EliminarAsync(id, ct);
        return NoContent();
    }

    private ObjectResult NoEncontrado(long id) => Problem(
        title: "Dato no encontrado",
        detail: $"No existe un dato con ID {id}.",
        statusCode: StatusCodes.Status404NotFound);
}
