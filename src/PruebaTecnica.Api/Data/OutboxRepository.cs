using System.Data;
using Oracle.ManagedDataAccess.Client;
using PruebaTecnica.Api.Models;
using static PruebaTecnica.Api.Data.ComandoOracle;

namespace PruebaTecnica.Api.Data;

/// <summary>Implementacion con ADO.NET y ODP.NET de <see cref="IOutboxRepository"/>.</summary>
public sealed class OutboxRepository : IOutboxRepository
{
    private const int LargoMaximoError = 900;

    private readonly string _connectionString;

    /// <summary>Lee la cadena de conexion de la configuracion y falla al iniciar si falta.</summary>
    public OutboxRepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Oracle")
            ?? throw new InvalidOperationException(
                "Falta la cadena de conexion 'ConnectionStrings:Oracle'.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<NotificacionPendiente>> TomarPendientesAsync(int max, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_NOTIFICACIONES.SP_TOMAR_PENDIENTES");
        comando.Parameters.Add("p_max", OracleDbType.Int32, max, ParameterDirection.Input);
        comando.Parameters.Add("p_cursor", OracleDbType.RefCursor, ParameterDirection.Output);

        var pendientes = new List<NotificacionPendiente>();
        await using var lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            pendientes.Add(new NotificacionPendiente(
                Id: lector.GetInt64(lector.GetOrdinal("ID")),
                DatoId: lector.GetInt64(lector.GetOrdinal("DATO_ID")),
                Destino: lector.GetString(lector.GetOrdinal("DESTINO")),
                Intentos: lector.GetInt32(lector.GetOrdinal("INTENTOS"))));
        }
        return pendientes;
    }

    /// <inheritdoc />
    public async Task MarcarEnviadoAsync(long id, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_NOTIFICACIONES.SP_MARCAR_ENVIADO");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        await comando.ExecuteNonQueryAsync(ct);
    }

    /// <inheritdoc />
    public async Task RegistrarFalloAsync(long id, string error, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_NOTIFICACIONES.SP_REGISTRAR_FALLO");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        comando.Parameters.Add("p_error", OracleDbType.Varchar2, Recortar(error), ParameterDirection.Input);
        await comando.ExecuteNonQueryAsync(ct);
    }

    /// <inheritdoc />
    public async Task DescartarAsync(long id, string motivo, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_NOTIFICACIONES.SP_DESCARTAR");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        comando.Parameters.Add("p_motivo", OracleDbType.Varchar2, Recortar(motivo), ParameterDirection.Input);
        await comando.ExecuteNonQueryAsync(ct);
    }

    private static string Recortar(string texto) =>
        texto.Length <= LargoMaximoError ? texto : texto[..LargoMaximoError];
}