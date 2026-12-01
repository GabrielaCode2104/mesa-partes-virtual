using MesaPartes.Api.IntegrationTests.Instituciones;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento.Falso;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Almacenamiento;

/// <summary>
/// T081 (R-09): el trabajo diferido que borra el logotipo anterior solo lo hace si ninguna institución lo tiene como vigente,
/// con la API real, PostgreSQL real y el almacén falso en memoria.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class LimpiezaDeLogotiposJobTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private AlmacenDeLogotiposFalso Almacen => (AlmacenDeLogotiposFalso)_escenario.Servicios.GetRequiredService<IAlmacenDeLogotipos>();

    private async Task<string> GuardarAsync(int lado)
    {
        var guardado = await Almacen.GuardarAsync(_escenario.InstitucionA, ApoyoDeInstituciones.Png(lado, lado), TestContext.Current.CancellationToken);
        return guardado.Valor.Clave;
    }

    private async Task EjecutarAsync(string clave)
    {
        await using var ambito = _escenario.Servicios.CreateAsyncScope();
        await ambito.ServiceProvider.GetRequiredService<LimpiezaDeLogotiposJob>()
            .EliminarSiNoEstaEnUsoAsync(clave, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Borra_el_logotipo_anterior_si_ninguna_institucion_lo_usa()
    {
        var anterior = await GuardarAsync(100);
        var vigente = await GuardarAsync(110);
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE instituciones SET logotipo_clave = '{vigente}' WHERE id = '{_escenario.InstitucionA}'");

        await EjecutarAsync(anterior);

        Assert.DoesNotContain(anterior, Almacen.Objetos.Keys);
        Assert.Contains(vigente, Almacen.Objetos.Keys);
    }

    [Fact]
    public async Task Conserva_el_logotipo_si_volvio_a_ser_el_vigente_durante_la_espera()
    {
        var clave = await GuardarAsync(100);
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE instituciones SET logotipo_clave = '{clave}' WHERE id = '{_escenario.InstitucionA}'");

        await EjecutarAsync(clave);

        Assert.Contains(clave, Almacen.Objetos.Keys);
    }

    [Fact]
    public async Task Una_clave_que_no_es_de_un_logotipo_se_ignora()
    {
        var clave = await GuardarAsync(100);

        await EjecutarAsync("../otra-cosa");

        Assert.Contains(clave, Almacen.Objetos.Keys);
    }

    [Fact]
    public async Task Es_idempotente_si_el_objeto_ya_no_existe()
    {
        var clave = await GuardarAsync(100);
        await EjecutarAsync(clave);

        await EjecutarAsync(clave);

        Assert.DoesNotContain(clave, Almacen.Objetos.Keys);
    }

    [Fact]
    public void Sin_servidor_de_trabajos_la_limpieza_se_programa_sin_hacer_nada_ni_fallar()
    {
        var programador = _escenario.Servicios.GetRequiredService<MesaPartes.Infrastructure.Almacenamiento.IProgramadorDeLimpiezaDeLogotipos>();

        programador.Programar(Almacen.Objetos.Keys.FirstOrDefault() ?? "instituciones/0197a000-0000-7000-8000-00000000000a/logotipo/" + new string('a', 64) + ".png", TimeSpan.FromHours(24));

        Assert.IsType<ProgramadorDeLimpiezaInactivo>(programador);
    }
}
