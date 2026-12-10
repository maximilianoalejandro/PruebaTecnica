using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Errors;
using PruebaTecnica.Api.Notificaciones;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// Swagger muestra los comentarios /// del codigo. El XML lo genera la compilacion
// (GenerateDocumentationFile en el .csproj) y queda junto al ejecutable.
builder.Services.AddSwaggerGen(opciones =>
{
    opciones.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Prueba tecnica - API de datos",
        Version = "v1",
        Description = "CRUD sobre la tabla DATOS (Oracle, PKG_DATOS), listado paginado de a 20 " +
                      "y notificacion de pesos especiales a RabbitMQ y Zendesk."
    });
    opciones.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "PruebaTecnica.Api.xml"));
});

// Errores en formato ProblemDetails (RFC 9457), incluidos los de validacion automatica.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ManejadorExcepciones>();

// Configuracion de RabbitMQ, Zendesk y las notificaciones. Se valida al arrancar: si falta
// un dato, la API no inicia y el mensaje dice cual.
builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.Seccion))
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ZendeskOptions>()
    .Bind(builder.Configuration.GetSection(ZendeskOptions.Seccion))
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<NotificacionesOptions>()
    .Bind(builder.Configuration.GetSection(NotificacionesOptions.Seccion))
    .ValidateDataAnnotations().ValidateOnStart();

// Los repositorios no guardan estado (cada llamada abre y cierra su conexion), asi que una
// sola instancia sirve a las peticiones y al servicio en segundo plano.
builder.Services.AddSingleton<IDatosRepository, DatosRepository>();
builder.Services.AddSingleton<IOutboxRepository, OutboxRepository>();

// Clientes de los sistemas externos.
builder.Services.AddSingleton<IPublicadorRabbitMq, PublicadorRabbitMq>();
builder.Services.AddHttpClient<IClienteZendesk, ClienteZendesk>((servicios, http) =>
{
    var zendesk = servicios.GetRequiredService<IOptions<ZendeskOptions>>().Value;
    http.BaseAddress = new Uri(zendesk.UrlBase.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(10);

    // Token de API de Zendesk: Basic con "correo/token:apiKey".
    var credenciales = Convert.ToBase64String(
        Encoding.UTF8.GetBytes($"{zendesk.Correo}/token:{zendesk.ApiKey}"));
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credenciales);
});

// Envia las notificaciones pendientes mientras la API esta en marcha.
builder.Services.AddHostedService<ProcesadorOutbox>();

var app = builder.Build();

app.UseExceptionHandler();

// Documento OpenAPI en /swagger/v1/swagger.json e interfaz en /swagger, en cualquier entorno:
// el enunciado pide que esten disponibles al ejecutar la API.
app.UseSwagger();
app.UseSwaggerUI(opciones => opciones.DocumentTitle = "Prueba tecnica - API de datos");

// La raiz lleva a la interfaz, para no tener que recordar la ruta.
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.MapControllers();

app.Run();
