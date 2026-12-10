using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace PruebaTecnica.Api.Data;

/// <summary>Utilidad comun a los repositorios.</summary>
internal static class ComandoOracle
{
    /// <summary>Crea un comando que invoca un procedimiento almacenado con parametros por nombre.</summary>
    public static OracleCommand Preparar(OracleConnection conexion, string procedimiento)
    {
        var comando = conexion.CreateCommand();
        comando.CommandText = procedimiento;
        comando.CommandType = CommandType.StoredProcedure;
        comando.BindByName = true; // los parametros se asocian por nombre, no por posicion
        return comando;
    }
}