namespace PruebaTecnica.Api.Models;

/// <summary>Fila del listado: un dato mas la cantidad de registros que tiene su codigo.</summary>
public sealed record DatoListado(
    long Id,
    string Codigo,
    int Secuencia,
    DateTime FechaRecepcion,
    decimal Peso,
    string? Descripcion,
    long TotalCodigo);

/// <summary>Una pagina del listado y el total de registros de la tabla.</summary>
public sealed record ResultadoPagina(IReadOnlyList<DatoListado> Items, long TotalRegistros);
