using PruebaTecnica.Api.Models;

namespace PruebaTecnica.Api.Data;

/// <summary>Acceso a la tabla outbox a traves de PKG_NOTIFICACIONES.</summary>
public interface IOutboxRepository
{
    /// <summary>Devuelve hasta <paramref name="max"/> notificaciones pendientes cuya hora ya llego.</summary>
    Task<IReadOnlyList<NotificacionPendiente>> TomarPendientesAsync(int max, CancellationToken ct);

    /// <summary>Marca la notificacion como enviada.</summary>
    Task MarcarEnviadoAsync(long id, CancellationToken ct);

    /// <summary>Registra un fallo y programa el siguiente intento con espera creciente.</summary>
    Task RegistrarFalloAsync(long id, string error, CancellationToken ct);

    /// <summary>Descarta una notificacion que ya no tiene sentido.</summary>
    Task DescartarAsync(long id, string motivo, CancellationToken ct);
}