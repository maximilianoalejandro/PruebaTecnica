using Microsoft.Extensions.Options;
using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Notificaciones;

/// <summary>
/// Servicio en segundo plano que envia las notificaciones anotadas en la tabla outbox.
/// Cada pocos segundos pide las pendientes cuya hora de reintento ya llego, las envia a
/// RabbitMQ o Zendesk y registra el resultado. Si un envio falla, la fila queda pendiente
/// con una espera creciente (5, 10, 20... hasta 300 s). Como el estado vive en la base,
/// nada se pierde si un servicio externo cae o si la API se reinicia.
/// </summary>
public sealed class ProcesadorOutbox(
    IOutboxRepository outbox,
    IDatosRepository datos,
    IPublicadorRabbitMq rabbit,
    IClienteZendesk zendesk,
    IOptions<NotificacionesOptions> opciones,
    ILogger<ProcesadorOutbox> logger) : BackgroundService
{
    private readonly NotificacionesOptions _opciones = opciones.Value;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        logger.LogInformation("Servicio de notificaciones iniciado (revision cada {Segundos} s).",
            _opciones.IntervaloSegundos);

        using var reloj = new PeriodicTimer(TimeSpan.FromSeconds(_opciones.IntervaloSegundos));
        try
        {
            do
            {
                try
                {
                    // Mientras el lote venga lleno puede haber mas: se sigue sin esperar.
                    while (await ProcesarLoteAsync(ct) == _opciones.LoteMaximo) { }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // Por ejemplo, la base de datos no responde. El servicio no debe morir.
                    logger.LogError(ex, "No se pudo revisar la tabla de notificaciones; se reintenta.");
                }
            }
            while (await reloj.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // Apagado normal de la API.
        }
    }

    /// <summary>
    /// Procesa un lote de pendientes y devuelve cuantas habia. Es internal (y no private)
    /// solo para que las pruebas puedan llamarlo sin esperar al temporizador.
    /// </summary>
    internal async Task<int> ProcesarLoteAsync(CancellationToken ct)
    {
        var pendientes = await outbox.TomarPendientesAsync(_opciones.LoteMaximo, ct);
        foreach (var notificacion in pendientes)
            await ProcesarAsync(notificacion, ct);
        return pendientes.Count;
    }

    private async Task ProcesarAsync(NotificacionPendiente notificacion, CancellationToken ct)
    {
        try
        {
            var dato = await datos.ObtenerAsync(notificacion.DatoId, ct);
            if (dato is null)
            {
                // Solo se notifica lo que esta guardado: si lo borraron, ya no hay nada que avisar.
                await outbox.DescartarAsync(notificacion.Id, "El dato ya no existe.", ct);
                logger.LogInformation("Notificacion {Id} descartada: el dato {DatoId} ya no existe.",
                    notificacion.Id, notificacion.DatoId);
                return;
            }

            switch (notificacion.Destino)
            {
                case "RABBITMQ":
                    await rabbit.PublicarDatoCreadoAsync(dato.Id, ct);
                    break;
                case "ZENDESK":
                    await zendesk.CrearTicketSiNoExisteAsync(dato, ct);
                    break;
                default:
                    throw new InvalidOperationException($"Destino desconocido: {notificacion.Destino}.");
            }

            await outbox.MarcarEnviadoAsync(notificacion.Id, ct);
            logger.LogInformation("Notificacion {Id} enviada a {Destino} (dato {DatoId}).",
                notificacion.Id, notificacion.Destino, notificacion.DatoId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Si el fallo ocurre justo despues de enviar y antes de marcar, el siguiente intento
            // repite el envio: RabbitMQ puede recibir el aviso dos veces (el mensaje lleva el ID
            // del dato para que el consumidor lo ignore) y Zendesk no duplica el ticket.
            logger.LogWarning(
                "Fallo el envio {Id} a {Destino} (dato {DatoId}, intento {Intento}): {Mensaje}",
                notificacion.Id, notificacion.Destino, notificacion.DatoId,
                notificacion.Intentos + 1, ex.Message);

            await outbox.RegistrarFalloAsync(notificacion.Id, ex.Message, ct);
        }
    }
}
