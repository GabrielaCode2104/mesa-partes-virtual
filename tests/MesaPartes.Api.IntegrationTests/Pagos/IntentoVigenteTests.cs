using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Pagos;

/// <summary>
/// T362 (enmienda 9, FR-277): mientras el último intento esté pendiente y su orden vigente, <c>iniciarPago</c> responde
/// <c>200</c> con el mismo intento, la misma dirección de pago y <c>reutilizado</c>; el primero responde <c>201</c>. Dos clics
/// seguidos dejan una sola orden, y pasadas 24 horas se crea un intento nuevo.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class IntentoVigenteTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private Guid _solicitante;
    private string _cookie = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        (_tramite, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe", "15.00");
        var (cuenta, cookie) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "70000001", "solicitante@ejemplo.pe");
        _solicitante = cuenta.Id;
        _cookie = cookie;
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        db.Add(CredencialesDePago.Crear(
            _escenario.InstitucionA, ModoDePago.Prueba, "APP_USR-token-de-prueba-7c2d", "firma-secreta-de-prueba", Guid.NewGuid(), _escenario.Reloj.AhoraUtc).Valor);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Dos_clics_seguidos_dejan_una_sola_orden_y_el_segundo_responde_200_con_el_mismo_intento()
    {
        var expediente = await PresentarAsync();

        var primero = await IniciarAsync(expediente);
        var segundo = await IniciarAsync(expediente);

        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segundo.StatusCode);
        var a = await EscenarioDeInvitaciones.JsonAsync(primero);
        var b = await EscenarioDeInvitaciones.JsonAsync(segundo);
        Assert.False(a.GetProperty("reutilizado").GetBoolean());
        Assert.True(b.GetProperty("reutilizado").GetBoolean());
        Assert.Equal(a.GetProperty("pagoId").GetGuid(), b.GetProperty("pagoId").GetGuid());
        Assert.Equal(a.GetProperty("urlDePago").GetString(), b.GetProperty("urlDePago").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}' AND url_de_pago IS NOT NULL AND estado_cambiado_en = creado_en"));
    }

    [Fact]
    public async Task Pasadas_24_horas_se_crea_un_intento_nuevo_con_201()
    {
        var expediente = await PresentarAsync();
        Assert.Equal(HttpStatusCode.Created, (await IniciarAsync(expediente)).StatusCode);
        // Se envejece el intento en la base y no el reloj, para que la sesión del solicitante siga vigente.
        await _escenario.EjecutarComoPropietarioAsync(
            $"UPDATE pagos SET creado_en = creado_en - interval '24 hours', estado_cambiado_en = estado_cambiado_en - interval '24 hours' WHERE expediente_id = '{expediente}'");

        var nuevo = await IniciarAsync(expediente);

        Assert.Equal(HttpStatusCode.Created, nuevo.StatusCode);
        Assert.False((await EscenarioDeInvitaciones.JsonAsync(nuevo)).GetProperty("reutilizado").GetBoolean());
        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}'"));
    }

    [Fact]
    public async Task Ocho_solicitudes_simultaneas_dejan_un_solo_intento_y_todas_reciben_el_mismo_sin_errores()
    {
        // T385 (enmienda 10): el índice único parcial cierra la carrera que T362 dejaba abierta.
        var expediente = await PresentarAsync();

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => IniciarAsync(expediente)));

        Assert.All(respuestas, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, $"Respondió {(int)r.StatusCode}."));
        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.Created);
        var pagos = new HashSet<Guid>();
        foreach (var respuesta in respuestas)
        {
            pagos.Add((await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("pagoId").GetGuid());
        }

        Assert.Single(pagos);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM pagos WHERE expediente_id = '{expediente}' AND estado = 'pendiente' AND url_de_pago IS NOT NULL"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PagoIniciado}' AND entidad_id = '{pagos.Single()}'"));
    }

    [Fact]
    public async Task La_base_rechaza_un_segundo_intento_pendiente_con_orden_aunque_se_escriba_sql_directo()
    {
        var expediente = await PresentarAsync();
        Assert.Equal(HttpStatusCode.Created, (await IniciarAsync(expediente)).StatusCode);

        // El SQL va por psql como propietario: el error de PostgreSQL llega en el mensaje.
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _escenario.EjecutarComoPropietarioAsync(
            "INSERT INTO pagos (id, institucion_id, expediente_id, monto, moneda, estado, modo, referencia, orden_id, url_de_pago, " +
            "requiere_revision, requiere_reembolso, creado_en, estado_cambiado_en) " +
            "SELECT gen_random_uuid(), institucion_id, expediente_id, monto, moneda, estado, modo, " +
            "'p' || replace(gen_random_uuid()::text, '-', ''), 'ORD-OTRA', url_de_pago || '-otra', false, false, creado_en, estado_cambiado_en " +
            $"FROM pagos WHERE expediente_id = '{expediente}'"));

        Assert.Contains("duplicate key value violates unique constraint \"ux_pagos_pendiente_con_orden\"", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_lista_y_el_seguimiento_muestran_el_pago_en_curso_solo_mientras_el_intento_esta_vigente()
    {
        // T363 (FR-278, FR-286): la consulta real del último intento con RLS.
        var expediente = await PresentarAsync();
        Assert.False(await PagoEnCursoEnElSeguimientoAsync(expediente));
        Assert.Equal("pendiente", await PasoPagoAsync(expediente));

        Assert.Equal(HttpStatusCode.Created, (await IniciarAsync(expediente)).StatusCode);

        Assert.True(await PagoEnCursoEnElSeguimientoAsync(expediente));
        Assert.Equal("actual", await PasoPagoAsync(expediente));
        var lista = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/expedientes", ApoyoDeAcceso.SubdominioA, cookie: _cookie));
        Assert.True(lista.GetProperty("expedientes").EnumerateArray().Single(e => e.GetProperty("id").GetGuid() == expediente).GetProperty("pagoEnCurso").GetBoolean());

        await _escenario.EjecutarComoPropietarioAsync($"UPDATE pagos SET creado_en = creado_en - interval '24 hours' WHERE expediente_id = '{expediente}'");
        Assert.False(await PagoEnCursoEnElSeguimientoAsync(expediente));
    }

    [Fact]
    public async Task El_seguimiento_trae_el_costo_y_debe_pagar_para_mostrar_el_monto_en_la_pantalla_41()
    {
        // T368 (enmienda 9, FR-282): la pantalla 41 toma el monto del expediente y no de la navegación.
        var expediente = await PresentarAsync();

        var cuerpo = await SeguimientoAsync(expediente);

        Assert.Equal("15.00", cuerpo.GetProperty("costo").GetString());
        Assert.True(cuerpo.GetProperty("debePagar").GetBoolean());
    }

    private async Task<bool> PagoEnCursoEnElSeguimientoAsync(Guid expediente)
        => (await SeguimientoAsync(expediente)).GetProperty("pagoEnCurso").GetBoolean();

    private async Task<string?> PasoPagoAsync(Guid expediente)
        => (await SeguimientoAsync(expediente)).GetProperty("avance").EnumerateArray()
            .Single(p => p.GetProperty("nombre").GetString() == "Pago").GetProperty("estado").GetString();

    private async Task<System.Text.Json.JsonElement> SeguimientoAsync(Guid expediente)
        => await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{expediente}", ApoyoDeAcceso.SubdominioA, cookie: _cookie));

    private Task<HttpResponseMessage> IniciarAsync(Guid expediente)
        => _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/pagos", ApoyoDeAcceso.SubdominioA, null, _cookie);

    /// <summary>Presenta directamente un expediente de S/ 15.00, que queda en <c>pendiente_pago</c>.</summary>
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
}
