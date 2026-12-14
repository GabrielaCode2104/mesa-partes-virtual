using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.Extensions.DependencyInjection;
using static MesaPartes.Api.IntegrationTests.Registro.ApoyoDeRegistro;

namespace MesaPartes.Api.IntegrationTests.Registro;

/// <summary>T097 (FR-007, FR-009): el trabajo que elimina los registros pendientes y los códigos vencidos.</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class LimpiezaDeRegistrosJobTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<int> EjecutarAsync()
    {
        await using var ambito = _escenario.Servicios.CreateAsyncScope();
        return await ambito.ServiceProvider.GetRequiredService<LimpiezaDeRegistrosJob>().LimpiarAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Un_registro_vigente_no_se_elimina()
    {
        await RegistroIdAsync(await _escenario.IniciarAsync());

        Assert.Equal(0, await EjecutarAsync());
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
    }

    [Fact]
    public async Task Un_registro_pendiente_vencido_se_elimina_con_sus_codigos_y_con_el_la_persona_no_queda_en_la_base()
    {
        await RegistroIdAsync(await _escenario.IniciarAsync());
        // Enmienda 30: el registro tiene un solo código, el del correo.
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM codigos_verificacion WHERE registro_pendiente_id IS NOT NULL"));
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(61));

        var eliminados = await EjecutarAsync();

        Assert.True(eliminados >= 1);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM registros_pendientes"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM codigos_verificacion WHERE registro_pendiente_id IS NOT NULL"));
    }

    [Fact]
    public async Task El_trabajo_es_idempotente_y_no_toca_las_cuentas_ya_creadas()
    {
        var registro = await RegistroIdAsync(await _escenario.IniciarAsync());
        await _escenario.VerificarAsync(registro, await _escenario.CodigoAsync());
        _escenario.Reloj.Avanzar(TimeSpan.FromDays(2));

        await EjecutarAsync();
        Assert.Equal(0, await EjecutarAsync());

        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM casillas"));
        Assert.Equal(3, await _escenario.ContarAsync("SELECT count(*) FROM aceptaciones"));
    }

    [Fact]
    public void El_trabajo_recurrente_se_programa_cada_hora()
    {
        Assert.Equal("15 * * * *", LimpiezaDeRegistrosJob.Cron);
        Assert.Equal("limpieza-de-registros", LimpiezaDeRegistrosJob.IdentificadorRecurrente);
    }
}
