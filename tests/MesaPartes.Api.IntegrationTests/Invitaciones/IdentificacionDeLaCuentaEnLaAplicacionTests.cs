using System.Net;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Invitaciones;

/// <summary>
/// T148 (FR-023, P063): la cuenta que se registra en la aplicación autenticadora se distingue por el emisor
/// («Mesa de Partes Virtual · &lt;subdominio&gt;» o «· Plataforma») y por el correo; el DNI nunca aparece. Antes el emisor era siempre
/// «Mesa de Partes Virtual» y la cuenta del superadministrador y la del administrador de una institución se veían idénticas.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class IdentificacionDeLaCuentaEnLaAplicacionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniDelSuperadministrador = "70000001";
    private const string DniDelAdministrador = "45678912";
    private const string CorreoDelSuperadministrador = "ana.torres@plataforma.pe";
    private const string CorreoDelAdministrador = "rosa.quispe@ejemplo.pe";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync() => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private static (string Etiqueta, string Emisor, string Consulta) Descomponer(string uriOtpauth)
    {
        var uri = new Uri(uriOtpauth);
        var emisor = System.Web.HttpUtility.ParseQueryString(uri.Query)["issuer"]!;
        return (Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')), emisor, uri.Query);
    }

    private async Task<string> UriDelSuperadministradorAsync()
    {
        await _escenario.ConfigurarPlataformaAsync($"Ana Torres Ríos <{CorreoDelSuperadministrador}>, beto.salas@plataforma.pe");
        var token = await _escenario.TokenEnviadoAAsync(CorreoDelSuperadministrador);
        var activacion = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", "admin", new
        {
            token, dni = DniDelSuperadministrador, celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena,
        });
        Assert.Equal(HttpStatusCode.Created, activacion.StatusCode);
        return await IniciarConfiguracionAsync("admin", EscenarioDeInvitaciones.CookieDe(activacion));
    }

    private async Task<string> UriDelAdministradorAsync(string subdominio, Guid institucion, string correo, string dni)
    {
        var token = await _escenario.CrearInvitacionAsync(institucion, Roles.AdministradorDeInstitucion, "Rosa Quispe Mamani", correo);
        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", subdominio, new { token, dni, celular = "987654321" });
        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        var codigoCelular = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Sms);
        var activacion = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", subdominio, new
        {
            token, dni, celular = "987654321", contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo, codigoCelular,
        });
        Assert.Equal(HttpStatusCode.Created, activacion.StatusCode);
        return await IniciarConfiguracionAsync(subdominio, EscenarioDeInvitaciones.CookieDe(activacion));
    }

    private async Task<string> IniciarConfiguracionAsync(string subdominio, string cookie)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/cuenta/segundo-factor", subdominio, null, cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("uriOtpauth").GetString()!;
    }

    [Fact]
    public async Task La_cuenta_del_superadministrador_se_identifica_como_Plataforma_con_su_correo_y_sin_DNI()
    {
        var uri = await UriDelSuperadministradorAsync();

        var (etiqueta, emisor, consulta) = Descomponer(uri);
        Assert.Equal("Mesa de Partes Virtual · Plataforma", emisor);
        Assert.Equal($"Mesa de Partes Virtual · Plataforma:{CorreoDelSuperadministrador}", etiqueta);
        Assert.DoesNotContain(DniDelSuperadministrador, uri, StringComparison.Ordinal);
        Assert.DoesNotContain(DniDelSuperadministrador, consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_cuenta_del_administrador_de_una_institucion_se_identifica_con_su_subdominio_y_su_correo_y_sin_DNI()
    {
        var uri = await UriDelAdministradorAsync("invita-a", _escenario.InstitucionA, CorreoDelAdministrador, DniDelAdministrador);

        var (etiqueta, emisor, _) = Descomponer(uri);
        Assert.Equal("Mesa de Partes Virtual · invita-a", emisor);
        Assert.Equal($"Mesa de Partes Virtual · invita-a:{CorreoDelAdministrador}", etiqueta);
        Assert.DoesNotContain(DniDelAdministrador, uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Las_cuentas_de_la_plataforma_y_de_una_institucion_ya_no_se_ven_identicas()
    {
        var plataforma = Descomponer(await UriDelSuperadministradorAsync());
        var institucion = Descomponer(await UriDelAdministradorAsync("invita-b", _escenario.InstitucionB, CorreoDelAdministrador, DniDelAdministrador));

        Assert.NotEqual(plataforma.Emisor, institucion.Emisor);
        Assert.NotEqual(plataforma.Etiqueta, institucion.Etiqueta);
        Assert.Equal("Mesa de Partes Virtual · invita-b", institucion.Emisor);
    }
}
