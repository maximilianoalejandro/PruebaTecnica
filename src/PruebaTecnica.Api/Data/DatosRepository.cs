using System.Data;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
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
    public async Task<long> InsertarAsync(NuevoDato dato, CancellationToken ct)
    {
        await using var conexion = new OracleConnection(_connectionString);
        await conexion.OpenAsync(ct);

        await using var comando = Preparar(conexion, "PKG_DATOS.SP_INSERTAR");
        comando.Parameters.Add("p_codigo", OracleDbType.Varchar2, dato.Codigo, ParameterDirection.Input);
        comando.Parameters.Add("p_secuencia", OracleDbType.Int32, dato.Secuencia, ParameterDirection.Input);
        comando.Parameters.Add("p_fecha_recepcion", OracleDbType.TimeStamp, dato.FechaRecepcion, ParameterDirection.Input);
        comando.Parameters.Add("p_peso", OracleDbType.Decimal, dato.Peso, ParameterDirection.Input);
        comando.Parameters.Add("p_descripcion", OracleDbType.Varchar2,
            (object?)dato.Descripcion ?? DBNull.Value, ParameterDirection.Input);
        var id = comando.Parameters.Add("p_id", OracleDbType.Decimal, ParameterDirection.Output);

        // Sin una transaccion abierta, ODP.NET confirma (COMMIT) al terminar el procedimiento.
        await comando.ExecuteNonQueryAsync(ct);
        return ((OracleDecimal)id.Value).ToInt64();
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

    /// <summary>Crea un comando que invoca un procedimiento almacenado con parametros por nombre.</summary>
    private static OracleCommand Preparar(OracleConnection conexion, string procedimiento)
    {
        var comando = conexion.CreateCommand();
        comando.CommandText = procedimiento;
        comando.CommandType = CommandType.StoredProcedure;
        comando.BindByName = true; // los parametros se asocian por nombre, no por posicion
        return comando;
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
