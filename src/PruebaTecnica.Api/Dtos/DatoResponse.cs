using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Dtos;

/// <summary>Un dato recibido.</summary>
/// <param name="Id">Identificador, generado por la secuencia SEQ_DATOS.</param>
/// <param name="Codigo">Codigo del dato.</param>
/// <param name="Secuencia">Numero de secuencia dentro del codigo.</param>
/// <param name="FechaRecepcion">Fecha y hora de recepcion.</param>
/// <param name="Peso">Peso, con hasta 4 decimales.</param>
/// <param name="Descripcion">Descripcion opcional, hasta 320 caracteres. Es null si no tiene.</param>
public sealed record DatoResponse(
    long Id,
    string Codigo,
    int Secuencia,
    DateTime FechaRecepcion,
    decimal Peso,
    string? Descripcion)
{
    /// <summary>Convierte la fila de la base en la respuesta de la API.</summary>
    public static DatoResponse Desde(Dato d) =>
        new(d.Id, d.Codigo, d.Secuencia, d.FechaRecepcion, d.Peso, d.Descripcion);
}
