using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using PruebaTecnica.Api.Dtos;

namespace PruebaTecnica.Tests;

/// <summary>Reglas de entrada de los DTOs del POST y del PATCH.</summary>
public class ValidacionesTests
{
    // Las mismas opciones que usa ASP.NET Core al leer el cuerpo: camelCase y sin distinguir mayusculas.
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    private static CrearDatoRequest Peticion(decimal peso, string codigo = "COD-1", string? descripcion = "x") => new()
    {
        Codigo = codigo,
        Secuencia = 1,
        FechaRecepcion = new DateTime(2026, 12, 10, 10, 0, 0),
        Peso = peso,
        Descripcion = descripcion
    };

    private static List<ValidationResult> Validar(object peticion)
    {
        var errores = new List<ValidationResult>();
        Validator.TryValidateObject(peticion, new ValidationContext(peticion), errores, validateAllProperties: true);
        return errores;
    }

    // --- 1. Validacion del POST ---

    [Fact]
    public void Peso_con_mas_de_4_decimales_se_rechaza()
    {
        var errores = Validar(Peticion(1.23456m));

        var error = Assert.Single(errores);
        Assert.Contains("4 decimales", error.ErrorMessage);
    }

    [Fact]
    public void Peso_negativo_se_rechaza()
    {
        var errores = Validar(Peticion(-1m));

        Assert.Single(errores);
    }

    [Theory]
    [InlineData("1.50000")]   // ceros sobrantes: el valor tiene 1 decimal significativo
    [InlineData("100.6401")]
    [InlineData("0")]
    public void Peso_valido_se_acepta(string peso)
    {
        var errores = Validar(Peticion(decimal.Parse(peso, System.Globalization.CultureInfo.InvariantCulture)));

        Assert.Empty(errores);
    }

    // --- 2. Normalizacion al crear ---

    [Fact]
    public void El_codigo_se_guarda_sin_espacios_y_en_mayusculas()
    {
        var nuevo = Peticion(10m, codigo: "  cod-1 ").ANuevoDato();

        Assert.Equal("COD-1", nuevo.Codigo);
    }

    [Fact]
    public void La_descripcion_vacia_se_guarda_como_null()
    {
        var nuevo = Peticion(10m, descripcion: "").ANuevoDato();

        Assert.Null(nuevo.Descripcion);
    }

    // --- 3. PATCH restringido a la descripcion ---

    [Theory]
    [InlineData("""{"descripcion":"x","peso":1}""")]
    [InlineData("""{"codigo":"OTRO"}""")]
    [InlineData("""{"id":5,"descripcion":"x"}""")]
    public void Un_campo_distinto_de_descripcion_se_rechaza_al_leer_el_cuerpo(string json)
    {
        // ASP.NET Core convierte esta excepcion en un 400: la peticion no llega al controlador.
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<ActualizarDescripcionRequest>(json, OpcionesWeb));
    }

    [Fact]
    public void Un_cuerpo_sin_descripcion_no_es_valido()
    {
        var peticion = JsonSerializer.Deserialize<ActualizarDescripcionRequest>("{}", OpcionesWeb)!;

        var error = Assert.Single(Validar(peticion));
        Assert.Contains("descripcion", error.ErrorMessage);
    }

    [Fact]
    public void Descripcion_null_es_valida_y_borra()
    {
        var peticion = JsonSerializer.Deserialize<ActualizarDescripcionRequest>("""{"descripcion":null}""", OpcionesWeb)!;

        Assert.Empty(Validar(peticion));
        Assert.True(peticion.DescripcionIndicada);
        Assert.Null(peticion.DescripcionNormalizada);
    }
}
