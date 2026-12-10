using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PruebaTecnica.Api.Controllers;
using PruebaTecnica.Api.Dtos;
using PruebaTecnica.Api.Models;
using PruebaTecnica.Api.Notificaciones;

namespace PruebaTecnica.Tests;

/// <summary>Umbral de notificacion en el POST y envio de las notificaciones pendientes.</summary>
public class NotificacionesTests
{
    private static readonly IOptions<NotificacionesOptions> Opciones =
        Options.Create(new NotificacionesOptions { UmbralPeso = 100.64m, LoteMaximo = 20 });

    // --- 4. Umbral de notificacion (Peso > 100,64, estricto) ---

    [Theory]
    [InlineData("100.64", false)]    // justo en el umbral: no notifica
    [InlineData("100.6401", true)]   // apenas por encima: notifica
    [InlineData("50", false)]
    [InlineData("150", true)]
    public async Task Crear_notifica_solo_si_el_peso_supera_el_umbral(string peso, bool esperado)
    {
        var datos = new DatosFalsos();
        var controlador = new DatosController(datos, Opciones);
        var peticion = new CrearDatoRequest
        {
            Codigo = "COD-1",
            Secuencia = 1,
            FechaRecepcion = new DateTime(2026, 12, 10, 10, 0, 0),
            Peso = decimal.Parse(peso, System.Globalization.CultureInfo.InvariantCulture)
        };

        var resultado = await controlador.Crear(peticion, CancellationToken.None);

        Assert.IsType<CreatedAtActionResult>(resultado.Result);
        Assert.Equal(esperado, datos.UltimoNotificar);
    }

    // --- 5. ProcesadorOutbox ---

    private sealed class Escenario
    {
        public DatosFalsos Datos { get; } = new();
        public OutboxFalso Outbox { get; } = new();
        public RabbitFalso Rabbit { get; } = new();
        public ZendeskFalso Zendesk { get; } = new();

        public ProcesadorOutbox Procesador() => new(
            Outbox, Datos, Rabbit, Zendesk, Opciones, NullLogger<ProcesadorOutbox>.Instance);

        public void AgregarDato(long id) =>
            Datos.Datos[id] = new Dato(id, "COD-1", 1, new DateTime(2026, 12, 10, 10, 0, 0), 150m, null);
    }

    [Fact]
    public async Task Cada_destino_se_envia_a_su_cliente_y_queda_marcado_como_enviado()
    {
        var e = new Escenario();
        e.AgregarDato(7);
        e.Outbox.Pendientes.Add(new NotificacionPendiente(Id: 1, DatoId: 7, Destino: "RABBITMQ", Intentos: 0));
        e.Outbox.Pendientes.Add(new NotificacionPendiente(Id: 2, DatoId: 7, Destino: "ZENDESK", Intentos: 0));

        await e.Procesador().ProcesarLoteAsync(CancellationToken.None);

        Assert.Equal([7L], e.Rabbit.Publicados);
        Assert.Equal([7L], e.Zendesk.Tickets);
        Assert.Equal([1L, 2L], e.Outbox.Enviadas);
        Assert.Empty(e.Outbox.Fallidas);
    }

    [Fact]
    public async Task Si_un_destino_falla_se_registra_el_fallo_y_el_otro_se_envia_igual()
    {
        var e = new Escenario();
        e.AgregarDato(7);
        e.Zendesk.Fallar = true;
        e.Outbox.Pendientes.Add(new NotificacionPendiente(1, 7, "RABBITMQ", 0));
        e.Outbox.Pendientes.Add(new NotificacionPendiente(2, 7, "ZENDESK", 0));

        await e.Procesador().ProcesarLoteAsync(CancellationToken.None);

        // RabbitMQ salio bien; Zendesk queda pendiente para reintentar, con el error anotado.
        Assert.Equal([1L], e.Outbox.Enviadas);
        var fallo = Assert.Single(e.Outbox.Fallidas);
        Assert.Equal(2, fallo.Id);
        Assert.Contains("Zendesk no responde", fallo.Error);
    }

    [Fact]
    public async Task Si_el_dato_ya_no_existe_la_notificacion_se_descarta_sin_enviar()
    {
        var e = new Escenario();   // sin datos: el 7 fue borrado
        e.Outbox.Pendientes.Add(new NotificacionPendiente(1, 7, "RABBITMQ", 0));

        await e.Procesador().ProcesarLoteAsync(CancellationToken.None);

        Assert.Equal([1L], e.Outbox.Descartadas);
        Assert.Empty(e.Rabbit.Publicados);
        Assert.Empty(e.Outbox.Enviadas);
    }
}
