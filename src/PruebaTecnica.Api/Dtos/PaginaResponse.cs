namespace PruebaTecnica.Api.Dtos;

/// <summary>Una pagina de resultados y los datos necesarios para recorrer el resto.</summary>
/// <typeparam name="T">Tipo de cada elemento de la pagina.</typeparam>
/// <param name="Items">Elementos de la pagina. Vacia si la pagina pedida pasa de la ultima.</param>
/// <param name="Pagina">Numero de la pagina devuelta, desde 1.</param>
/// <param name="TamanoPagina">Cantidad maxima de elementos por pagina.</param>
/// <param name="TotalRegistros">Cantidad total de registros, sumando todas las paginas.</param>
/// <param name="TotalPaginas">Cantidad total de paginas.</param>
public sealed record PaginaResponse<T>(
    IReadOnlyList<T> Items,
    int Pagina,
    int TamanoPagina,
    long TotalRegistros,
    long TotalPaginas);
