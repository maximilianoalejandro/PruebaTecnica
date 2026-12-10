using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Data;

/// <summary>Acceso a la tabla DATOS a traves del package PKG_DATOS.</summary>
public interface IDatosRepository
{
    /// <summary>Devuelve el dato con ese ID, o null si no existe.</summary>
    Task<Dato?> ObtenerAsync(long id, CancellationToken ct);
}
