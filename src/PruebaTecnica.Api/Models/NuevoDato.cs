namespace PruebaTecnica.Api.Models;

/// <summary>Datos necesarios para crear un registro. El ID lo asigna la base.</summary>
public sealed record NuevoDato(
    string Codigo,
    int Secuencia,
    DateTime FechaRecepcion,
    decimal Peso,
    string? Descripcion);
