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

    /// <summary>
    /// Inserta un dato y devuelve el ID que le asigno la secuencia. Lanza OracleException
    /// con el numero 1 (ORA-00001) si el codigo y la secuencia ya existen.
    /// </summary>
    /// <param name="dato">Datos a guardar.</param>
    /// <param name="notificar">
    /// Si es true, anota en la tabla outbox las notificaciones del dato (RabbitMQ y Zendesk)
    /// en la misma transaccion: o se guardan las dos cosas, o ninguna.
    /// </param>
    /// <param name="ct">Cancela la operacion.</param>
    Task<long> InsertarAsync(NuevoDato dato, bool notificar, CancellationToken ct);

    /// <summary>
    /// Cambia solo la descripcion (null la borra). Lanza OracleException con el numero
    /// 20001 si el ID no existe.
    /// </summary>
    Task ActualizarDescripcionAsync(long id, string? descripcion, CancellationToken ct);

    /// <summary>Elimina el dato. Lanza OracleException con el numero 20001 si el ID no existe.</summary>
    Task EliminarAsync(long id, CancellationToken ct);
}
