using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Dtos;

/// <summary>Un dato del listado, con la cantidad de registros que tiene su codigo.</summary>
/// <param name="Id">Identificador, generado por la secuencia SEQ_DATOS.</param>
/// <param name="Codigo">Codigo del dato.</param>
/// <param name="Secuencia">Numero de secuencia dentro del codigo.</param>
/// <param name="FechaRecepcion">Fecha y hora de recepcion.</param>
/// <param name="Peso">Peso, con hasta 4 decimales.</param>
/// <param name="Descripcion">Descripcion opcional, hasta 320 caracteres. Es null si no tiene.</param>
/// <param name="TotalCodigo">Cantidad de registros de la tabla que tienen este mismo codigo.</param>
public sealed record DatoListadoResponse(
    long Id,
    string Codigo,
    int Secuencia,
    DateTime FechaRecepcion,
    decimal Peso,
    string? Descripcion,
    long TotalCodigo)
{
    /// <summary>Convierte la fila del listado en la respuesta de la API.</summary>
    public static DatoListadoResponse Desde(DatoListado d) =>
        new(d.Id, d.Codigo, d.Secuencia, d.FechaRecepcion, d.Peso, d.Descripcion, d.TotalCodigo);
}
