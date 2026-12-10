using System.Globalization;
using System.Text;
using System.Text.Json;
using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Notificaciones;

/// <summary>Crea tickets en Zendesk para los datos con peso especial.</summary>
public interface IClienteZendesk
{
    /// <summary>
    /// Crea el ticket del dato, salvo que ya exista uno con <c>external_id = datos-{id}</c>.
    /// Es idempotente: llamarla varias veces para el mismo dato deja un solo ticket.
    /// Lanza una excepcion si Zendesk no esta disponible o responde con error.
    /// </summary>
    Task CrearTicketSiNoExisteAsync(Dato dato, CancellationToken ct);
}

/// <summary>Cliente HTTP de Zendesk. La URL y las credenciales vienen de la configuracion.</summary>
public sealed class ClienteZendesk(HttpClient http, ILogger<ClienteZendesk> logger) : IClienteZendesk
{
    /// <inheritdoc />
    public async Task CrearTicketSiNoExisteAsync(Dato dato, CancellationToken ct)
    {
        var externalId = $"datos-{dato.Id}";

        // Si un intento anterior creo el ticket pero no alcanzo a anotarlo, no se duplica.
        if (await ExisteAsync(externalId, ct))
        {
            logger.LogInformation("El ticket {ExternalId} ya existe en Zendesk; no se crea otro.", externalId);
            return;
        }

        var peticion = new
        {
            ticket = new
            {
                external_id = externalId,
                subject = $"Peso especial: dato {dato.Id} (codigo {dato.Codigo}, peso {Formato(dato.Peso)})",
                comment = new
                {
                    body = $"Codigo: {dato.Codigo}\n"
                         + $"Secuencia: {dato.Secuencia}\n"
                         + $"Peso: {Formato(dato.Peso)}\n"
                         + $"Fecha de recepcion: {dato.FechaRecepcion:yyyy-MM-dd HH:mm:ss.ffffff}"
                }
            }
        };

        // El cuerpo se serializa completo antes de enviarlo, para que vaya con Content-Length.
        // PostAsJsonAsync lo enviaria por partes (Transfer-Encoding: chunked), y el mock de
        // Zendesk, un servidor HTTP/1.0, cierra la conexion sin responder.
        using var contenido = new StringContent(
            JsonSerializer.Serialize(peticion), Encoding.UTF8, "application/json");
        using var respuesta = await http.PostAsync("api/v2/tickets.json", contenido, ct);
        respuesta.EnsureSuccessStatusCode();
    }

    private async Task<bool> ExisteAsync(string externalId, CancellationToken ct)
    {
        var consulta = Uri.EscapeDataString($"external_id:{externalId}");
        using var respuesta = await http.GetAsync($"api/v2/search.json?query={consulta}", ct);
        respuesta.EnsureSuccessStatusCode();

        await using var contenido = await respuesta.Content.ReadAsStreamAsync(ct);
        using var documento = await JsonDocument.ParseAsync(contenido, cancellationToken: ct);
        return documento.RootElement.TryGetProperty("results", out var resultados)
            && resultados.GetArrayLength() > 0;
    }

    // Siempre con punto decimal, sin depender de la cultura del servidor.
    private static string Formato(decimal peso) => peso.ToString("0.####", CultureInfo.InvariantCulture);
}
