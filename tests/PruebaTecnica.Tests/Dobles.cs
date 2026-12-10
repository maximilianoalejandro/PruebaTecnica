using PruebaTecnica.Api.Data;
using PruebaTecnica.Api.Models;
using PruebaTecnica.Api.Notificaciones;

namespace PruebaTecnica.Tests;

// Dobles de prueba escritos a mano: guardan en memoria lo que se les pidio, para que
// cada prueba pueda revisar que llamadas hizo el codigo. No se conectan a nada.

/// <summary>Repositorio de datos en memoria.</summary>
internal sealed class DatosFalsos : IDatosRepository
{
    public Dictionary<long, Dato> Datos { get; } = new();

    /// <summary>Valor de "notificar" que recibio la ultima insercion.</summary>
    public bool? UltimoNotificar { get; private set; }

    private long _siguienteId = 1000;

    public Task<Dato?> ObtenerAsync(long id, CancellationToken ct) =>
        Task.FromResult(Datos.GetValueOrDefault(id));

    public Task<long> InsertarAsync(NuevoDato dato, bool notificar, CancellationToken ct)
    {
        UltimoNotificar = notificar;
        var id = _siguienteId++;
        Datos[id] = new Dato(id, dato.Codigo, dato.Secuencia, dato.FechaRecepcion, dato.Peso, dato.Descripcion);
        return Task.FromResult(id);
    }

    public Task<ResultadoPagina> ListarPaginadoAsync(int pagina, int tamano, CancellationToken ct) =>
        throw new NotImplementedException();

    public Task ActualizarDescripcionAsync(long id, string? descripcion, CancellationToken ct) =>
        throw new NotImplementedException();

    public Task EliminarAsync(long id, CancellationToken ct) =>
        throw new NotImplementedException();
}

/// <summary>Tabla outbox en memoria: devuelve las pendientes indicadas y anota los resultados.</summary>
internal sealed class OutboxFalso : IOutboxRepository
{
    public List<NotificacionPendiente> Pendientes { get; } = new();
    public List<long> Enviadas { get; } = new();
    public List<(long Id, string Error)> Fallidas { get; } = new();
    public List<long> Descartadas { get; } = new();

    public Task<IReadOnlyList<NotificacionPendiente>> TomarPendientesAsync(int max, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<NotificacionPendiente>>(Pendientes.Take(max).ToList());

    public Task MarcarEnviadoAsync(long id, CancellationToken ct) { Enviadas.Add(id); return Task.CompletedTask; }

    public Task RegistrarFalloAsync(long id, string error, CancellationToken ct) { Fallidas.Add((id, error)); return Task.CompletedTask; }

    public Task DescartarAsync(long id, string motivo, CancellationToken ct) { Descartadas.Add(id); return Task.CompletedTask; }
}

/// <summary>RabbitMQ falso. Con <see cref="Fallar"/> simula que el broker no esta disponible.</summary>
internal sealed class RabbitFalso : IPublicadorRabbitMq
{
    public bool Fallar { get; set; }
    public List<long> Publicados { get; } = new();

    public Task PublicarDatoCreadoAsync(long datoId, CancellationToken ct)
    {
        if (Fallar) throw new InvalidOperationException("RabbitMQ no responde");
        Publicados.Add(datoId);
        return Task.CompletedTask;
    }
}

/// <summary>Zendesk falso. Con <see cref="Fallar"/> simula que el servicio no esta disponible.</summary>
internal sealed class ZendeskFalso : IClienteZendesk
{
    public bool Fallar { get; set; }
    public List<long> Tickets { get; } = new();

    public Task CrearTicketSiNoExisteAsync(Dato dato, CancellationToken ct)
    {
        if (Fallar) throw new HttpRequestException("Zendesk no responde");
        Tickets.Add(dato.Id);
        return Task.CompletedTask;
    }
}
