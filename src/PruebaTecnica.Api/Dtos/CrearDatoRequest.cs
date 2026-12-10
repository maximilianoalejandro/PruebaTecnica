using System.ComponentModel.DataAnnotations;
using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Dtos;

/// <summary>Datos para crear un registro.</summary>
public sealed class CrearDatoRequest : IValidatableObject
{
    /// <summary>Peso maximo que admite la columna NUMBER(19,4): 15 enteros y 4 decimales.</summary>
    private const decimal PesoMaximo = 999_999_999_999_999.9999m;

    /// <summary>
    /// Codigo del dato, hasta 32 caracteres. Se guarda sin espacios al inicio ni al final y
    /// en mayusculas, para que coincida con el filtro y el conteo por codigo.
    /// </summary>
    /// <example>COD-00001</example>
    [Required(ErrorMessage = "El codigo es obligatorio.")]
    [StringLength(32, ErrorMessage = "El codigo admite hasta 32 caracteres.")]
    public string? Codigo { get; init; }

    /// <summary>Numero de secuencia dentro del codigo, desde 1. No puede repetirse para un mismo codigo.</summary>
    /// <example>21</example>
    [Required(ErrorMessage = "La secuencia es obligatoria.")]
    [Range(1, int.MaxValue, ErrorMessage = "La secuencia debe ser un entero mayor o igual a 1.")]
    public int? Secuencia { get; init; }

    /// <summary>Fecha y hora de recepcion, por ejemplo 2026-12-09T14:30:00. Se guarda con microsegundos.</summary>
    /// <example>2026-12-09T14:30:00</example>
    [Required(ErrorMessage = "La fecha de recepcion es obligatoria.")]
    public DateTime? FechaRecepcion { get; init; }

    /// <summary>Peso, desde 0 y con hasta 4 decimales. Un peso mayor que 100,64 genera una notificacion.</summary>
    /// <example>125.5</example>
    [Required(ErrorMessage = "El peso es obligatorio.")]
    public decimal? Peso { get; init; }

    /// <summary>Descripcion opcional, hasta 320 caracteres.</summary>
    /// <example>Recepcion en bodega central</example>
    [StringLength(320, ErrorMessage = "La descripcion admite hasta 320 caracteres.")]
    public string? Descripcion { get; init; }

    /// <summary>Reglas que no se pueden expresar con un atributo simple.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (Peso is { } peso)
        {
            if (peso < 0 || peso > PesoMaximo)
                yield return new ValidationResult(
                    "El peso debe estar entre 0 y 999999999999999,9999.", [nameof(Peso)]);
            else if (Math.Round(peso, 4) != peso)
                // Sin esta regla Oracle redondearia en silencio y se guardaria otro valor.
                yield return new ValidationResult(
                    "El peso admite hasta 4 decimales.", [nameof(Peso)]);
        }
    }

    /// <summary>
    /// Convierte la peticion, ya validada, en el dato a guardar. Normaliza el codigo y
    /// trata la descripcion vacia como ausente (Oracle guarda '' como NULL).
    /// </summary>
    public NuevoDato ANuevoDato() => new(
        Codigo!.Trim().ToUpperInvariant(),
        Secuencia!.Value,
        FechaRecepcion!.Value,
        Peso!.Value,
        string.IsNullOrEmpty(Descripcion) ? null : Descripcion);
}
