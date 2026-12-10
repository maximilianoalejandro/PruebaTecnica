using System.Data;
using Oracle.ManagedDataAccess.Client;
using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Data;

/// <summary>
/// Implementacion con ADO.NET y ODP.NET. Cada metodo abre su conexion, llama a un
/// procedimiento de PKG_DATOS y la cierra al terminar: ODP.NET mantiene un pool de
/// conexiones, asi que abrir y cerrar es barato.
/// </summary>
public sealed class DatosRepository : IDatosRepository
{
    private readonly string _connectionString;

    /// <summary>Lee la cadena de conexion de la configuracion y falla al iniciar si falta.</summary>
    public DatosRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Oracle")
            ?? throw new InvalidOperationException(
                "Falta la cadena de conexion 'ConnectionStrings:Oracle'.");
    }

    /// <inheritdoc />
    public async Task<Dato?> ObtenerAsync(long id, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = conexion.CreateCommand();
        comando.CommandText = "PKG_DATOS.SP_OBTENER";
        comando.CommandType = CommandType.StoredProcedure;
        comando.BindByName = true; // los parametros se asocian por nombre, no por posicion
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        comando.Parameters.Add("p_cursor", OracleDbType.RefCursor, ParameterDirection.Output);

        // El procedimiento devuelve un cursor; ExecuteReader lo expone como un reader.
        await using var lector = await comando.ExecuteReaderAsync(ct);
        return await lector.ReadAsync(ct) ? Mapear(lector) : null;
    }

    private static Dato Mapear(OracleDataReader r) => new(
        Id: r.GetInt64(r.GetOrdinal("ID")),
        Codigo: r.GetString(r.GetOrdinal("CODIGO")),
        Secuencia: r.GetInt32(r.GetOrdinal("SECUENCIA")),
        FechaRecepcion: r.GetDateTime(r.GetOrdinal("FECHARECEPCION")),
        Peso: r.GetDecimal(r.GetOrdinal("PESO")),
        Descripcion: r.IsDBNull(r.GetOrdinal("DESCRIPCION"))
            ? null
            : r.GetString(r.GetOrdinal("DESCRIPCION")));
}
