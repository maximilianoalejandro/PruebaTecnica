using System.Data;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using PruebaTecnica.Api.Models;
using static PruebaTecnica.Api.Data.ComandoOracle;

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

        await using var comando = Preparar(conexion, "PKG_DATOS.SP_OBTENER");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        comando.Parameters.Add("p_cursor", OracleDbType.RefCursor, ParameterDirection.Output);

        // El procedimiento devuelve un cursor; ExecuteReader lo expone como un reader.
        await using var lector = await comando.ExecuteReaderAsync(ct);
        return await lector.ReadAsync(ct) ? Mapear(lector) : null;
    }

    /// <inheritdoc />
    public async Task<ResultadoPagina> ListarPaginadoAsync(int pagina, int tamano, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_DATOS.SP_LISTAR_PAGINADO");
        comando.Parameters.Add("p_pagina", OracleDbType.Int32, pagina, ParameterDirection.Input);
        comando.Parameters.Add("p_tamano", OracleDbType.Int32, tamano, ParameterDirection.Input);
        var total = comando.Parameters.Add("p_total", OracleDbType.Decimal, ParameterDirection.Output);
        comando.Parameters.Add("p_cursor", OracleDbType.RefCursor, ParameterDirection.Output);

        var items = new List<DatoListado>(tamano);
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
                items.Add(MapearListado(lector));
        }

        // El total es un parametro de salida escalar: se lee despues de ejecutar.
        return new ResultadoPagina(items, ((OracleDecimal)total.Value).ToInt64());
    }

    /// <inheritdoc />
    public async Task<long> InsertarAsync(NuevoDato dato, bool notificar, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        // Una sola transaccion: el dato y sus notificaciones se confirman juntos. Si algo falla
        // (por ejemplo, un codigo y secuencia repetidos), al salir sin Commit se deshace todo.
        await using var transaccion = await conexion.BeginTransactionAsync(ct);

        long id;
        await using (var comando = Preparar(conexion, "PKG_DATOS.SP_INSERTAR"))
        {
            comando.Parameters.Add("p_codigo", OracleDbType.Varchar2, dato.Codigo, ParameterDirection.Input);
            comando.Parameters.Add("p_secuencia", OracleDbType.Int32, dato.Secuencia, ParameterDirection.Input);
            comando.Parameters.Add("p_fecha_recepcion", OracleDbType.TimeStamp, dato.FechaRecepcion, ParameterDirection.Input);
            comando.Parameters.Add("p_peso", OracleDbType.Decimal, dato.Peso, ParameterDirection.Input);
            comando.Parameters.Add("p_descripcion", OracleDbType.Varchar2,
                (object?)dato.Descripcion ?? DBNull.Value, ParameterDirection.Input);
            var salida = comando.Parameters.Add("p_id", OracleDbType.Decimal, ParameterDirection.Output);

            await comando.ExecuteNonQueryAsync(ct);
            id = ((OracleDecimal)salida.Value).ToInt64();
        }

        if (notificar)
        {
            await using var encolar = Preparar(conexion, "PKG_NOTIFICACIONES.SP_ENCOLAR");
            encolar.Parameters.Add("p_dato_id", OracleDbType.Int64, id, ParameterDirection.Input);
            await encolar.ExecuteNonQueryAsync(ct);
        }

        await transaccion.CommitAsync(ct);
        return id;
    }
    /// <inheritdoc />
    public async Task ActualizarDescripcionAsync(long id, string? descripcion, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_DATOS.SP_ACTUALIZAR_DESCRIPCION");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);
        comando.Parameters.Add("p_descripcion", OracleDbType.Varchar2,
            (object?)descripcion ?? DBNull.Value, ParameterDirection.Input);

        await comando.ExecuteNonQueryAsync(ct);
    }

    /// <inheritdoc />
    public async Task EliminarAsync(long id, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_DATOS.SP_ELIMINAR");
        comando.Parameters.Add("p_id", OracleDbType.Int64, id, ParameterDirection.Input);

        await comando.ExecuteNonQueryAsync(ct);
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

    private static DatoListado MapearListado(OracleDataReader r) => new(
        Id: r.GetInt64(r.GetOrdinal("ID")),
        Codigo: r.GetString(r.GetOrdinal("CODIGO")),
        Secuencia: r.GetInt32(r.GetOrdinal("SECUENCIA")),
        FechaRecepcion: r.GetDateTime(r.GetOrdinal("FECHARECEPCION")),
        Peso: r.GetDecimal(r.GetOrdinal("PESO")),
        Descripcion: r.IsDBNull(r.GetOrdinal("DESCRIPCION"))
            ? null
            : r.GetString(r.GetOrdinal("DESCRIPCION")),
        TotalCodigo: r.GetInt64(r.GetOrdinal("TOTAL_CODIGO")));
}
