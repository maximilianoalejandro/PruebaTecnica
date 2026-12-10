using System.ComponentModel.DataAnnotations;

namespace PruebaTecnica.Api.Notificaciones;

/// <summary>Conexion a RabbitMQ (seccion "RabbitMq" de la configuracion).</summary>
public sealed class RabbitMqOptions
{
    /// <summary>Nombre de la seccion en appsettings.json.</summary>
    public const string Seccion = "RabbitMq";

    /// <summary>Servidor de RabbitMQ.</summary>
    [Required] public string Host { get; init; } = "";

    /// <summary>Puerto AMQP.</summary>
    [Range(1, 65535)] public int Puerto { get; init; } = 5672;

    /// <summary>Usuario.</summary>
    [Required] public string Usuario { get; init; } = "";

    /// <summary>Clave.</summary>
    [Required] public string Clave { get; init; } = "";

    /// <summary>Virtual host.</summary>
    [Required] public string VirtualHost { get; init; } = "/";

    /// <summary>Cola donde se publican los pesos especiales. Debe existir.</summary>
    [Required] public string Cola { get; init; } = "";
}

/// <summary>Conexion a Zendesk (seccion "Zendesk" de la configuracion).</summary>
public sealed class ZendeskOptions
{
    /// <summary>Nombre de la seccion en appsettings.json.</summary>
    public const string Seccion = "Zendesk";

    /// <summary>URL base, por ejemplo http://localhost:8084.</summary>
    [Required, Url] public string UrlBase { get; init; } = "";

    /// <summary>Correo del usuario de la API.</summary>
    [Required] public string Correo { get; init; } = "";

    /// <summary>API key. La autenticacion es Basic con "correo/token:apiKey".</summary>
    [Required] public string ApiKey { get; init; } = "";
}

/// <summary>Reglas de las notificaciones de pesos especiales (seccion "Notificaciones").</summary>
public sealed class NotificacionesOptions
{
    /// <summary>Nombre de la seccion en appsettings.json.</summary>
    public const string Seccion = "Notificaciones";

    /// <summary>Se notifica cuando el peso es estrictamente mayor que este valor.</summary>
    public decimal UmbralPeso { get; init; } = 100.64m;

    /// <summary>Cada cuantos segundos el servicio revisa las notificaciones pendientes.</summary>
    [Range(1, 3600)] public int IntervaloSegundos { get; init; } = 3;

    /// <summary>Maximo de notificaciones que se procesan por revision.</summary>
    [Range(1, 500)] public int LoteMaximo { get; init; } = 20;
}