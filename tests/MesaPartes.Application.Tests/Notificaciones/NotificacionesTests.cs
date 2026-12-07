using MesaPartes.Application.Notificaciones;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Notificaciones;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Notificaciones;

/// <summary>
/// T406 (enmienda 20, FR-249, FR-294, PA-12): el titular lista las notificaciones de su casilla y abre una. La primera lectura es
/// el acuse de recibo automático: se guarda y se audita una sola vez. La notificación de otra cuenta no existe para quien consulta.
/// Septiembre de 2026, lunes a viernes de 8:00 a 17:00 en Lima.
/// </summary>
public sealed class NotificacionesTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 9, 10, 15, 0, 0, TimeSpan.Zero);

    private static readonly HorarioDeAtencion Horario =
        HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly RepositorioDeNotificacionesFalso _repositorio = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDeNotificaciones _notificaciones;
    private readonly Guid _titular = Guid.NewGuid();
    private readonly Guid _otraCuenta = Guid.NewGuid();

    public NotificacionesTests() => _notificaciones = new ServicioDeNotificaciones(_repositorio, _auditoria, _reloj);

    /// <summary>Deposita la observación del expediente 2026-<paramref name="numero"/> en la casilla del titular indicado.</summary>
    private NotificacionDeCasilla Depositar(Guid titular, int numero, DateTimeOffset depositadaEn)
    {
        var expediente = Guid.NewGuid();
        var notificacion = NotificacionDeCasilla.DeObservacion(
            Institucion, expediente, Guid.NewGuid(), Guid.NewGuid(), NumeroDeExpediente.Crear(2026, numero), depositadaEn, Horario,
            new HashSet<DateOnly>()).Valor;
        _repositorio.Notificaciones.Add((titular, new NotificacionEnCasilla(notificacion, NumeroDeExpediente.Crear(2026, numero).ToString(), Guid.NewGuid())));
        return notificacion;
    }

    [Fact]
    public async Task El_titular_lista_sus_notificaciones_de_la_mas_reciente_a_la_mas_antigua_con_las_sin_leer()
    {
        var antigua = Depositar(_titular, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));
        var reciente = Depositar(_titular, 2, new DateTimeOffset(2026, 9, 4, 23, 0, 0, TimeSpan.Zero)); // viernes a las 18:00
        antigua.RegistrarLectura(Ahora);
        Depositar(_otraCuenta, 3, Ahora);

        var pagina = await _notificaciones.ListarAsync(_titular, null, 1, Ct);

        Assert.Equal([reciente.Id, antigua.Id], pagina.Notificaciones.Select(n => n.Id));
        Assert.Equal(1, pagina.SinLeer);
        var vista = pagina.Notificaciones[0];
        Assert.Equal(TipoDeNotificacion.Observacion, vista.Tipo);
        Assert.Equal("Observación del expediente 2026-000002", vista.Titulo);
        Assert.Equal("2026-000002", vista.NumeroExpediente);
        Assert.Equal(reciente.ExpedienteId, vista.ExpedienteId);
        Assert.NotNull(vista.ConstanciaId);
        Assert.Equal(reciente.DepositadaEn, vista.DepositadaEn);
        Assert.Equal(new DateTimeOffset(2026, 9, 7, 13, 0, 0, TimeSpan.Zero), vista.SurteEfectoEn); // lunes a las 8:00
        Assert.Null(vista.PrimeraLecturaEn);
        Assert.Null(vista.PlazoConfirmacionHasta);
        Assert.Equal(Ahora, pagina.Notificaciones[1].PrimeraLecturaEn);
    }

    [Fact]
    public async Task La_lista_pide_la_pagina_de_20_y_el_tipo_indicado()
    {
        await _notificaciones.ListarAsync(_titular, TipoDeNotificacion.Observacion, 2, Ct);

        Assert.Equal((TipoDeNotificacion.Observacion, 20, 20), _repositorio.UltimaConsulta);
    }

    [Fact]
    public async Task Abrir_registra_la_primera_lectura_y_la_audita_una_sola_vez()
    {
        var notificacion = Depositar(_titular, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));

        var primera = await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct);
        _reloj.AhoraUtc = Ahora.AddHours(3);
        var segunda = await _notificaciones.AbrirAsync(_titular, notificacion.Id, Ct);

        Assert.True(primera.EsExito);
        Assert.Equal(Ahora, primera.Valor.PrimeraLecturaEn);
        Assert.Equal(Ahora, segunda.Valor.PrimeraLecturaEn);
        Assert.Equal(Ahora, notificacion.PrimeraLecturaEn);
        var leida = Assert.Single(_auditoria.Eventos);
        Assert.Equal(CatalogoDeAcciones.NotificacionLeida, leida.Accion);
        Assert.Equal(_titular, leida.ActorUsuarioId);
        Assert.Equal(Roles.Administrado, leida.ActorRol);
        Assert.Equal("notificacion", leida.EntidadTipo);
        Assert.Equal(notificacion.Id, leida.EntidadId);
        Assert.Equal(1, _repositorio.Guardados);
    }

    [Fact]
    public async Task La_notificacion_de_otra_cuenta_responde_no_encontrado_y_no_registra_la_lectura()
    {
        var ajena = Depositar(_otraCuenta, 1, new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero));

        var resultado = await _notificaciones.AbrirAsync(_titular, ajena.Id, Ct);

        Assert.Equal("no_encontrado", resultado.Error!.Codigo);
        Assert.Null(ajena.PrimeraLecturaEn);
        Assert.Empty(_auditoria.Eventos);
    }
}
