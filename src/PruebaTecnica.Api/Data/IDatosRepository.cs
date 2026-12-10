using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Data;

/// <summary>Acceso a la tabla DATOS a traves del package PKG_DATOS.</summary>
public interface IDatosRepository
{
    /// <summary>Devuelve el dato con ese ID, o null si no existe.</summary>
    Task<Dato?> ObtenerAsync(long id, CancellationToken ct);

    /// <summary>
    /// Devuelve una pagina del listado (del mas reciente al mas antiguo) y el total de
    /// registros. Una pagina mas alla de la ultima devuelve la lista vacia.
    /// </summary>
    /// <param name="pagina">Numero de pagina, desde 1.</param>
    /// <param name="tamano">Filas por pagina, mayor que 0.</param>
    /// <param name="ct">Cancela la consulta.</param>
    Task<ResultadoPagina> ListarPaginadoAsync(int pagina, int tamano, CancellationToken ct);
}
