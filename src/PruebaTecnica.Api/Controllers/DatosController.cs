using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Dtos;

namespace PruebaTecnica.Api.Controllers;

/// <summary>Operaciones sobre los datos recibidos.</summary>
[ApiController]
[Route("api/datos")]
[Produces("application/json")]
public sealed class DatosController(IDatosRepository repositorio) : ControllerBase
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
        if (dato is null)
            return Problem(
                title: "Dato no encontrado",
                detail: $"No existe un dato con ID {id}.",
                statusCode: StatusCodes.Status404NotFound);

        return DatoResponse.Desde(dato);
    }
}
