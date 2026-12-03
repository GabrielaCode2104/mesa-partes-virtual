using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using MesaPartes.Infrastructure.Plazos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Expedientes;

/// <summary>
/// T361 (enmienda 9, FR-276): el recálculo de los plazos guardados recorre todas las instituciones con su propio contexto (RLS),
/// corrige el vencimiento guardado con un cálculo anterior, audita el cambio en la institución del expediente y no hace nada en
/// una segunda corrida. El vencimiento «anterior» se simula restando un día en la base.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RecalculoDePlazosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _expedienteDeA;
    private Guid _expedienteDeB;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        var (tramiteDeA, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(_escenario, ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
        var (tramiteDeB, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(
            _escenario, ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
        var (cuentaDeA, _) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "70000001", "sa@ejemplo.pe");
        var (cuentaDeB, _) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionB, "70000002", "sb@ejemplo.pe");
        _expedienteDeA = await PresentarGratuitoAsync(_escenario.InstitucionA, tramiteDeA, cuentaDeA.Id);
        _expedienteDeB = await PresentarGratuitoAsync(_escenario.InstitucionB, tramiteDeB, cuentaDeB.Id);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Corrige_los_vencimientos_de_cada_institucion_y_audita_cada_cambio_en_la_suya()
    {
        var correctoDeA = await VencimientoAsync(_escenario.InstitucionA, _expedienteDeA);
        var correctoDeB = await VencimientoAsync(_escenario.InstitucionB, _expedienteDeB);
        await _escenario.EjecutarComoPropietarioAsync(
            "UPDATE expedientes SET vence_en = vence_en - interval '1 day', por_vencer_desde = por_vencer_desde - interval '1 day'");

        await EjecutarAsync();

        Assert.Equal(correctoDeA, await VencimientoAsync(_escenario.InstitucionA, _expedienteDeA));
        Assert.Equal(correctoDeB, await VencimientoAsync(_escenario.InstitucionB, _expedienteDeB));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}' AND entidad_id = '{_expedienteDeA}' AND institucion_id = '{_escenario.InstitucionA}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}' AND entidad_id = '{_expedienteDeB}' AND institucion_id = '{_escenario.InstitucionB}'"));
    }

    [Fact]
    public async Task Una_segunda_corrida_no_cambia_ni_audita_nada()
    {
        await _escenario.EjecutarComoPropietarioAsync("UPDATE expedientes SET vence_en = vence_en - interval '1 day'");
        await EjecutarAsync();

        await EjecutarAsync();

        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}'"));
    }

    [Fact]
    public async Task Sin_cambios_no_audita_nada()
    {
        await EjecutarAsync();

        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}'"));
    }

    // ---------- una sola vez por institución (T386, enmienda 10, R-226) ----------

    [Fact]
    public async Task La_primera_corrida_deja_una_fila_por_institucion_y_la_segunda_ya_no_recalcula()
    {
        await _escenario.EjecutarComoPropietarioAsync("UPDATE expedientes SET vence_en = vence_en - interval '1 day'");
        await EjecutarAsync();
        Assert.Equal(2, await _escenario.ContarAsync(
            "SELECT count(*) FROM ejecuciones_unicas WHERE clave = 'plazos.dias_habiles_r223' AND cantidad = 1"));

        // Un vencimiento alterado después ya no se toca: el recálculo de esta clave ya corrió.
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE expedientes SET vence_en = vence_en - interval '1 day' WHERE id = '{_expedienteDeA}'");
        var alterado = await VencimientoAsync(_escenario.InstitucionA, _expedienteDeA);
        await EjecutarAsync();

        Assert.Equal(alterado, await VencimientoAsync(_escenario.InstitucionA, _expedienteDeA));
        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}'"));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM ejecuciones_unicas"));
    }

    [Fact]
    public async Task Dos_corridas_simultaneas_dejan_una_fila_y_una_auditoria_por_expediente()
    {
        await _escenario.EjecutarComoPropietarioAsync("UPDATE expedientes SET vence_en = vence_en - interval '1 day'");

        await Task.WhenAll(EjecutarAsync(), EjecutarAsync(), EjecutarAsync());

        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM ejecuciones_unicas WHERE clave = 'plazos.dias_habiles_r223'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}' AND entidad_id = '{_expedienteDeA}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{CatalogoDeAcciones.PlazoRecalculado}' AND entidad_id = '{_expedienteDeB}'"));
    }

    [Fact]
    public async Task La_aplicacion_no_puede_modificar_ni_borrar_el_registro()
    {
        await EjecutarAsync();
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        await using var borrar = new Npgsql.NpgsqlCommand("DELETE FROM ejecuciones_unicas", conexion);
        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => borrar.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        Assert.Equal(Npgsql.PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    private async Task EjecutarAsync()
    {
        await using var ambito = _escenario.Ambito(null);
        await ambito.ServiceProvider.GetRequiredService<RecalculadorDePlazos>().EjecutarAsync(TestContext.Current.CancellationToken);
    }

    private async Task<DateTimeOffset?> VencimientoAsync(Guid institucion, Guid expedienteId)
    {
        await using var ambito = _escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        return await db.Set<Expediente>().Where(e => e.Id == expedienteId).Select(e => e.VenceEn).SingleAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Presenta un trámite gratuito directamente, con el horario de lunes a viernes que siembra la prueba.</summary>
    private async Task<Guid> PresentarGratuitoAsync(Guid institucion, Guid tramiteId, Guid solicitante)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = _escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == tramiteId, cancelacion);
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(_escenario.Reloj.AhoraUtc, cancelacion);
        var presentado = Expediente.Presentar(
            institucion, numero, TramiteCongelado.Desde(tramite), solicitante, Guid.NewGuid(), _escenario.Reloj.AhoraUtc, horario, new HashSet<DateOnly>()).Valor;
        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        await db.SaveChangesAsync(cancelacion);
        await transaccion.CommitAsync(cancelacion);
        return presentado.Expediente.Id;
    }
}
