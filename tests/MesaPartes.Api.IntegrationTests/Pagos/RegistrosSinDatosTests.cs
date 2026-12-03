using System.Diagnostics;
using System.Net;
using System.Text;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Pagos.Simulacion;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T265 (FR-255, RNF-19, SC-204, SC-007): los registros de la API (nivel <c>Trace</c>, con EF Core, ASP.NET Core y los ámbitos) y
/// las trazas de todas las fuentes, en todos los escenarios de pago, no contienen el token de acceso, la firma secreta, el
/// encabezado <c>x-signature</c>, el cuerpo del webhook, el DNI, los nombres, el correo ni el celular de prueba. Los datos de
/// tarjeta nunca llegan al sistema (se ingresan en la página de Mercado Pago), así que no hay nada que buscar de ellos. Los
/// controles demuestran que la captura sí ve las solicitudes y los comandos de la base: sin ellos, la ausencia podría deberse
/// a una captura ciega.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistrosSinDatosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Token = "APP_USR-token-de-registros-que-no-debe-salir-5c7d";
    private const string Secreto = "firma-secreta-de-registros-que-no-debe-salir";
    private const string DniDelSolicitante = "70000002";
    private const string CorreoDelSolicitante = "solicitante.registros@ejemplo.pe";
    private const string DniDelAdministrador = "60000002";
    private const string CorreoDelAdministrador = "admin.registros@ejemplo.pe";
    private const string Ruta = "/pagos/notificaciones/mercadopago";

    private readonly RegistrosCapturados _registros = new();
    private readonly List<string> _firmas = [];
    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private Guid _solicitante;
    private string _cookie = null!;
    private string _cookieDelAdministrador = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites, _registros);
        (_tramite, _cookieDelAdministrador) = await SiembraDePresentacion.SembrarTramiteActivoAsync(
            _escenario, ApoyoDeAcceso.SubdominioA, null, DniDelAdministrador, CorreoDelAdministrador, "15.00");
        var (cuenta, cookie) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, DniDelSolicitante, CorreoDelSolicitante);
        _solicitante = cuenta.Id;
        _cookie = cookie;
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Los_registros_y_las_trazas_de_todos_los_escenarios_de_pago_no_contienen_secretos_ni_datos_personales()
    {
        // Solo los escenarios de pago: la preparación inicia sesión y eso es del módulo 1 (ver la nota de T265 en tasks.md).
        _registros.Limpiar();
        using var capturaDeTrazas = new TrazasCapturadas();

        await RecorrerLosEscenariosDePagoAsync();

        var registros = _registros.Texto();
        var trazas = capturaDeTrazas.Texto();

        // Controles: la captura ve las solicitudes al webhook y los comandos de la base.
        Assert.True(_registros.Cantidad > 200, $"La captura de registros parece ciega: solo {_registros.Cantidad} registros.");
        Assert.Contains(Ruta, registros, StringComparison.Ordinal);
        Assert.Contains("INSERT INTO pagos", registros, StringComparison.Ordinal);
        Assert.Contains("UPDATE pagos", registros, StringComparison.Ordinal);
        Assert.True(capturaDeTrazas.Cantidad > 10, $"La captura de trazas parece ciega: solo {capturaDeTrazas.Cantidad} actividades.");
        Assert.Contains(Ruta, trazas, StringComparison.Ordinal);

        Assert.NotEmpty(_firmas);
        var prohibidos = new List<(string Nombre, string Valor)>
        {
            ("token de acceso", Token), ("firma secreta", Secreto),
            ("cuerpo del webhook", "\"data\":{\"id\""),
            ("DNI del solicitante", DniDelSolicitante), ("correo del solicitante", CorreoDelSolicitante),
            ("DNI del administrador", DniDelAdministrador), ("correo del administrador", CorreoDelAdministrador),
            ("nombres", "Rosa Quispe"), ("celular", "987654321"),
        };
        prohibidos.AddRange(_firmas.Select(f => ("x-signature", f)));

        foreach (var (nombre, valor) in prohibidos)
        {
            Assert.False(registros.Contains(valor, StringComparison.OrdinalIgnoreCase), $"Los registros contienen {nombre}.");
            Assert.False(trazas.Contains(valor, StringComparison.OrdinalIgnoreCase), $"Las trazas contienen {nombre}.");
        }
    }

    // ---------- escenarios ----------

    /// <summary>Credenciales, inicio, aprobado, rechazado, firma inválida, Mercado Pago caído y retorno del navegador.</summary>
    private async Task RecorrerLosEscenariosDePagoAsync()
    {
        // Credenciales: guardar (verificación con la pasarela simulada) y consultar su estado.
        var guardadas = await _escenario.PedirAsync(
            HttpMethod.Put, "/admin/pagos/credenciales", ApoyoDeAcceso.SubdominioA,
            new { accessToken = Token, webhookSecret = Secreto, modo = ModoDePago.Prueba }, _cookieDelAdministrador);
        Assert.Equal(HttpStatusCode.OK, guardadas.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/admin/pagos/credenciales", ApoyoDeAcceso.SubdominioA, null, _cookieDelAdministrador)).StatusCode);

        // Aprobado, con el retorno del navegador y la consulta del estado.
        var (aprobado, ordenAprobada) = await IniciarPagoAsync();
        Pasarela.Resolver(ordenAprobada, "aprobado");
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmar(ordenAprobada, "req-aprobado"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmar(ordenAprobada, "req-aprobado"))).StatusCode); // repetido
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(
            HttpMethod.Get, $"/expedientes/{aprobado}/pagos/estado?status=approved", ApoyoDeAcceso.SubdominioA, null, _cookie)).StatusCode);

        // Rechazado y reintento.
        var (rechazado, ordenRechazada) = await IniciarPagoAsync();
        Pasarela.Resolver(ordenRechazada, "rechazado");
        Assert.Equal(HttpStatusCode.OK, (await NotificarAsync(Firmar(ordenRechazada, "req-rechazado"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{rechazado}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie)).StatusCode);

        // Firma inválida y Mercado Pago caído.
        var (_, ordenPendiente) = await IniciarPagoAsync();
        Pasarela.Resolver(ordenPendiente, "aprobado");
        Assert.Equal(HttpStatusCode.Unauthorized, (await NotificarAsync(Firmar(ordenPendiente, "req-invalida", FirmadorDeWebhooks.FirmaInvalida))).StatusCode);
        Pasarela.Caida = true;
        try
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await NotificarAsync(Firmar(ordenPendiente, "req-caida"))).StatusCode);
        }
        finally
        {
            Pasarela.Caida = false;
        }
    }

    // ---------- apoyo ----------

    private PasarelaSimulada Pasarela => Servicio<PasarelaSimulada>();

    private T Servicio<T>()
        where T : notnull
    {
        using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        return ambito.ServiceProvider.GetRequiredService<T>();
    }

    /// <summary>Firma con el secreto de la institución y anota el valor de <c>v1</c> para buscarlo en los registros.</summary>
    private NotificacionDePago Firmar(string orden, string requestId, string? variante = null)
    {
        var firmador = Servicio<FirmadorDeWebhooks>();
        var notificacion = variante is null ? firmador.Firmar(orden, Secreto, requestId) : firmador.Firmar(orden, Secreto, requestId, variante);
        var v1 = notificacion.XSignature!.Split(',').Select(p => p.Trim()).Single(p => p.StartsWith("v1=", StringComparison.Ordinal))[3..];
        _firmas.Add(v1);
        return notificacion;
    }

    private async Task<(Guid Expediente, string Orden)> IniciarPagoAsync()
    {
        var expediente = await PresentarAsync();
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var pagoId = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("pagoId").GetGuid();

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var orden = await db.Set<Pago>().Where(p => p.Id == pagoId).Select(p => p.OrdenId).SingleAsync(TestContext.Current.CancellationToken);
        return (expediente, orden!);
    }

    private async Task<Guid> PresentarAsync()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        var ahora = _escenario.Reloj.AhoraUtc;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == _tramite, cancelacion);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(ahora, cancelacion);
        var presentado = Expediente.Presentar(
            _escenario.InstitucionA, numero, TramiteCongelado.Desde(tramite), _solicitante, Guid.NewGuid(), ahora,
            HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>()).Valor;
        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return presentado.Expediente.Id;
    }

    /// <summary>Envía la notificación como Mercado Pago, con su cuerpo JSON: sin cookie y sin <c>X-Requested-With</c>.</summary>
    private async Task<HttpResponseMessage> NotificarAsync(NotificacionDePago notificacion)
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Post, $"{Ruta}?data.id={Uri.EscapeDataString(notificacion.DataId ?? string.Empty)}&type={notificacion.Tipo}")
        {
            Content = new StringContent($"{{\"type\":\"{notificacion.Tipo}\",\"data\":{{\"id\":\"{notificacion.DataId}\"}}}}", Encoding.UTF8, "application/json"),
        };
        solicitud.Headers.Add("X-Forwarded-Host", $"{ApoyoDeAcceso.SubdominioA}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        solicitud.Headers.TryAddWithoutValidation("x-signature", notificacion.XSignature);
        solicitud.Headers.Add("x-request-id", notificacion.XRequestId);
        return await _escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    /// <summary>Escucha todas las fuentes de actividades y conserva nombre, etiquetas, eventos y equipaje de las terminadas.</summary>
    private sealed class TrazasCapturadas : IDisposable
    {
        private readonly List<string> _entradas = [];
        private readonly Lock _candado = new();
        private readonly ActivityListener _escucha;

        public TrazasCapturadas()
        {
            _escucha = new ActivityListener
            {
                ShouldListenTo = _ => true,
                Sample = (ref _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = Anotar,
            };
            ActivitySource.AddActivityListener(_escucha);
        }

        public int Cantidad
        {
            get
            {
                lock (_candado)
                {
                    return _entradas.Count;
                }
            }
        }

        public string Texto()
        {
            lock (_candado)
            {
                return string.Join('\n', _entradas);
            }
        }

        public void Dispose() => _escucha.Dispose();

        private void Anotar(Activity actividad)
        {
            var texto = new StringBuilder().Append(actividad.Source.Name).Append(": ").Append(actividad.DisplayName);
            foreach (var (clave, valor) in actividad.TagObjects)
            {
                texto.Append(' ').Append(clave).Append('=').Append(valor);
            }

            foreach (var evento in actividad.Events)
            {
                texto.Append(" evento ").Append(evento.Name);
                foreach (var (clave, valor) in evento.Tags)
                {
                    texto.Append(' ').Append(clave).Append('=').Append(valor);
                }
            }

            foreach (var (clave, valor) in actividad.Baggage)
            {
                texto.Append(" equipaje ").Append(clave).Append('=').Append(valor);
            }

            lock (_candado)
            {
                _entradas.Add(texto.ToString());
            }
        }
    }
}
