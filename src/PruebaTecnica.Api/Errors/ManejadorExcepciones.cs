using Microsoft.AspNetCore.Diagnostics;
using Oracle.ManagedDataAccess.Client;

namespace PruebaTecnica.Api.Errors;

/// <summary>
/// Ultima red de seguridad: convierte las excepciones que escapan de un controlador en
/// una respuesta ProblemDetails (RFC 9457) con el codigo HTTP que corresponde.
/// Nunca expone el mensaje interno de la excepcion: se registra en el log y al cliente
/// solo le llega un texto generico.
/// </summary>
public sealed class ManejadorExcepciones(
    IProblemDetailsService problemDetails,
    ILogger<ManejadorExcepciones> logger) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext contexto, Exception excepcion, CancellationToken ct)
    {
        var (estado, titulo, detalle) = excepcion switch
        {
            // PKG_DATOS lanza -20001 cuando el ID no existe.
            OracleException { Number: 20001 } => (
                StatusCodes.Status404NotFound,
                "Dato no encontrado",
                "No existe un dato con el ID indicado."),

            // ORA-00001: ya existe ese CODIGO con esa SECUENCIA (indice UX_DATOS_COD_SEC).
            OracleException { Number: 1 } => (
                StatusCodes.Status409Conflict,
                "Dato duplicado",
                "Ya existe un dato con el mismo codigo y la misma secuencia."),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Error inesperado",
                "Ocurrio un error al procesar la solicitud.")
        };

        if (estado >= 500)
            logger.LogError(excepcion, "Error no controlado en {Metodo} {Ruta}",
                contexto.Request.Method, contexto.Request.Path);
        else
            logger.LogWarning("{Titulo} en {Metodo} {Ruta}: ORA-{Codigo:00000}",
                titulo, contexto.Request.Method, contexto.Request.Path,
                (excepcion as OracleException)?.Number);

        contexto.Response.StatusCode = estado;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = contexto,
            ProblemDetails = { Status = estado, Title = titulo, Detail = detalle }
        });
    }
}
