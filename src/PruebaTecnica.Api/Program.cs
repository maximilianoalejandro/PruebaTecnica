using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Errors;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
// Swagger muestra los comentarios /// del codigo. El XML lo genera la compilacion
// (GenerateDocumentationFile en el .csproj) y queda junto al ejecutable.
builder.Services.AddSwaggerGen(opciones =>
{
    opciones.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "PruebaTecnica.Api.xml"));
});

// Errores en formato ProblemDetails (RFC 9457), incluidos los de validacion automatica.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ManejadorExcepciones>();

// Una instancia por peticion; la conexion a Oracle se abre y cierra dentro de cada llamada.
builder.Services.AddScoped<IDatosRepository, DatosRepository>();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();

app.Run();
