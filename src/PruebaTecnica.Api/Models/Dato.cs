namespace PruebaTecnica.Api.Models;

/// <summary>Fila de la tabla DATOS tal como la devuelve la base.</summary>
public sealed record Dato(
    long Id,
    string Codigo,
    int Secuencia,
    DateTime FechaRecepcion,
    decimal Peso,
    string? Descripcion);
