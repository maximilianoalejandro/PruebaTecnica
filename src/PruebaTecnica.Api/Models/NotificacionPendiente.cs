namespace PruebaTecnica.Api.Models;

/// <summary>Una fila de la tabla outbox que falta por enviar.</summary>
/// <param name="Id">Identificador de la notificacion.</param>
/// <param name="DatoId">ID del dato que se notifica.</param>
/// <param name="Destino">RABBITMQ o ZENDESK.</param>
/// <param name="Intentos">Cuantas veces se intento sin exito.</param>
public sealed record NotificacionPendiente(long Id, long DatoId, string Destino, int Intentos);