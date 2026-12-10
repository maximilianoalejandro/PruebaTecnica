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
