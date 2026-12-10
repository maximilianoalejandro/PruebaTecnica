using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace PruebaTecnica.Api.Notificaciones;

/// <summary>Publica en RabbitMQ el aviso de un dato con peso especial.</summary>
public interface IPublicadorRabbitMq
{
    /// <summary>
    /// Publica <c>{"id": N}</c> en la cola configurada, como mensaje persistente, y espera la
    /// confirmacion del broker. Lanza una excepcion si RabbitMQ no esta disponible.
    /// </summary>
    Task PublicarDatoCreadoAsync(long datoId, CancellationToken ct);
}

/// <summary>
/// Mantiene una conexion y un canal abiertos y los reutiliza. Si algo falla, los cierra y
/// el siguiente intento abre unos nuevos. Se usa desde un unico servicio, pero el
/// semaforo evita que dos llamadas simultaneas usen el canal a la vez.
/// </summary>
public sealed class PublicadorRabbitMq(IOptions<RabbitMqOptions> opciones) : IPublicadorRabbitMq, IAsyncDisposable
{
    private readonly RabbitMqOptions _opciones = opciones.Value;
    private readonly SemaphoreSlim _candado = new(1, 1);
    private IConnection? _conexion;
    private IChannel? _canal;

    /// <inheritdoc />
    public async Task PublicarDatoCreadoAsync(long datoId, CancellationToken ct)
    {
        await _candado.WaitAsync(ct);
        try
        {
            var canal = await ObtenerCanalAsync(ct);

            var cuerpo = JsonSerializer.SerializeToUtf8Bytes(new { id = datoId });
            var propiedades = new BasicProperties
            {
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent
            };

            // Con las confirmaciones activadas, esta llamada espera a que el broker acepte el
            // mensaje y lanza una excepcion si lo rechaza.
            await canal.BasicPublishAsync(
                exchange: string.Empty,          // exchange por defecto: enruta por nombre de cola
                routingKey: _opciones.Cola,
                mandatory: true,
                basicProperties: propiedades,
                body: cuerpo,
                cancellationToken: ct);
        }
        catch
        {
            await CerrarAsync();
            throw;
        }
        finally
        {
            _candado.Release();
        }
    }

    private async Task<IChannel> ObtenerCanalAsync(CancellationToken ct)
    {
        if (_canal is { IsOpen: true } && _conexion is { IsOpen: true })
            return _canal;

        await CerrarAsync();

        var fabrica = new ConnectionFactory
        {
            HostName = _opciones.Host,
            Port = _opciones.Puerto,
            UserName = _opciones.Usuario,
            Password = _opciones.Clave,
            VirtualHost = _opciones.VirtualHost,
            // Sin esto, un servidor que no responde bloquearia el envio mas de 30 segundos.
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            ContinuationTimeout = TimeSpan.FromSeconds(5)
        };

        _conexion = await fabrica.CreateConnectionAsync(ct);
        _canal = await _conexion.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            ct);

        // La cola ya existe (durable). Esta comprobacion falla si no esta, en vez de publicar
        // en el vacio: el exchange por defecto descarta en silencio lo que no tiene cola.
        await _canal.QueueDeclarePassiveAsync(_opciones.Cola, ct);
        return _canal;
    }

    private async Task CerrarAsync()
    {
        try { if (_canal is not null) await _canal.DisposeAsync(); } catch { /* ya estaba roto */ }
        try { if (_conexion is not null) await _conexion.DisposeAsync(); } catch { /* ya estaba rota */ }
        _canal = null;
        _conexion = null;
    }

    /// <summary>Cierra la conexion al apagar la API.</summary>
    public async ValueTask DisposeAsync()
    {
        await CerrarAsync();
        _candado.Dispose();
    }
}
