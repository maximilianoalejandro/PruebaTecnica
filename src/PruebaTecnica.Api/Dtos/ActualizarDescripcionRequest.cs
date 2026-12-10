using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PruebaTecnica.Api.Dtos;

/// <summary>
/// Actualizacion de un dato. Solo se puede modificar la descripcion: cualquier otro campo
/// en el cuerpo hace que la peticion se rechace con 400 antes de llegar a la base.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ActualizarDescripcionRequest : IValidatableObject
{
    private string? _descripcion;

    /// <summary>
    /// Nueva descripcion, hasta 320 caracteres. Debe venir siempre en el cuerpo: con
    /// <c>null</c> (o vacia) se borra la descripcion actual.
    /// </summary>
    /// <example>Revision de calidad completada</example>
    [StringLength(320, ErrorMessage = "La descripcion admite hasta 320 caracteres.")]
    public string? Descripcion
    {
        get => _descripcion;
        init
        {
            _descripcion = value;
            DescripcionIndicada = true;
        }
    }

    /// <summary>
    /// Es true solo si el JSON incluia el campo (aunque fuera null). El deserializador llama
    /// a <c>init</c> unicamente cuando la propiedad esta presente, y eso permite distinguir
    /// "no la envio" de "la envio con null".
    /// </summary>
    [JsonIgnore]
    public bool DescripcionIndicada { get; private init; }

    /// <summary>Exige que el campo venga en el cuerpo.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext contexto)
    {
        if (!DescripcionIndicada)
            yield return new ValidationResult(
                "Debe enviar 'descripcion' (use null para borrarla).", [nameof(Descripcion)]);
    }

    /// <summary>Descripcion a guardar: la cadena vacia se trata como ausente (Oracle la guarda como NULL).</summary>
    [JsonIgnore]
    public string? DescripcionNormalizada => string.IsNullOrEmpty(Descripcion) ? null : Descripcion;
}
