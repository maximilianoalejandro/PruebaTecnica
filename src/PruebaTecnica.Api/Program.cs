using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Errors;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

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
