using MesaPartes.Infrastructure;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Application.Tests.Persistencia;

/// <summary>
/// T450 (enmienda 24, R-227): fuera de desarrollo, toda conexión a un PostgreSQL que no es local (Neon) exige TLS con
/// <c>SSL Mode</c> igual a <c>Require</c>, <c>VerifyCA</c> o <c>VerifyFull</c>. Los servidores locales (Testcontainers,
/// Aspire) quedan fuera. Los mensajes nombran la configuración, nunca la cadena ni su contraseña.
/// </summary>
public class ExigenciaDeTlsTests
{
    private const string Contrasena = "contrasena-secreta-de-neon-1234";
    private const string Nombre = "ConnectionStrings:Aplicacion";

    private static string Remota(string? modo = null)
        => $"Host=ep-ejemplo-123456.us-east-1.aws.neon.tech;Database=mesapartes_entrega;Username=mpv_app;Password={Contrasena}"
            + (modo is null ? string.Empty : $";SSL Mode={modo}");

    [Theory]
    [InlineData("Require")]
    [InlineData("VerifyCA")]
    [InlineData("VerifyFull")]
    [InlineData("verifyfull")]
    public void Una_conexion_remota_con_TLS_obligatorio_se_acepta(string modo)
    {
        var cadena = Remota(modo);

        Assert.Equal(cadena, ExigenciaDeTls.Verificar(cadena, Nombre));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Disable")]
    [InlineData("Allow")]
    [InlineData("Prefer")]
    public void Una_conexion_remota_sin_TLS_obligatorio_se_rechaza_sin_mostrar_la_cadena(string? modo)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => ExigenciaDeTls.Verificar(Remota(modo), Nombre));

        Assert.Contains(Nombre, excepcion.Message, StringComparison.Ordinal);
        Assert.Contains("SSL Mode", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("neon.tech", excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("LOCALHOST")]
    public void Un_servidor_local_no_exige_TLS(string host)
    {
        var cadena = $"Host={host};Port=5432;Database=prueba;Username=mpv_app;Password=x";

        Assert.Equal(cadena, ExigenciaDeTls.Verificar(cadena, Nombre));
    }

    [Fact]
    public void Si_alguno_de_varios_servidores_es_remoto_se_exige_TLS()
    {
        var cadena = "Host=localhost,ep-ejemplo.neon.tech;Database=prueba;Username=mpv_app;Password=x";

        Assert.Throws<InvalidOperationException>(() => ExigenciaDeTls.Verificar(cadena, Nombre));
    }

    // ---------- En la composición de Infrastructure ----------

    private static Dictionary<string, string?> ConfiguracionRemota(string? modo) => new()
    {
        ["ConnectionStrings:Aplicacion"] = Remota(modo),
        ["ConnectionStrings:Cifrado"] = Remota(modo).Replace("mpv_app", "mpv_cifrado", StringComparison.Ordinal),
        ["Auditoria:ClaveHuella"] = Convert.ToBase64String(new byte[32]),
        ["Plataforma:DominioBase"] = "mesadepartesvirtual.win",
        ["Cifrado:ClaveMaestraLocal"] = Convert.ToBase64String(new byte[32]),
    };

    private static IServiceCollection Registrar(Dictionary<string, string?> valores, bool esDesarrollo)
        => new ServiceCollection().AgregarInfraestructura(
            new ConfigurationBuilder().AddInMemoryCollection(valores).Build(),
            esDesarrollo,
            esDesarrollo ? "Development" : "Production");

    [Theory]
    [InlineData("ConnectionStrings:Aplicacion")]
    [InlineData("ConnectionStrings:Cifrado")]
    [InlineData("ConnectionStrings:Hangfire")]
    public void Fuera_de_desarrollo_la_API_no_arranca_con_una_conexion_remota_sin_TLS(string sinTls)
    {
        var valores = ConfiguracionRemota("VerifyFull");
        valores["ConnectionStrings:Hangfire"] = Remota("VerifyFull").Replace("mpv_app", "mpv_hangfire", StringComparison.Ordinal);
        valores[sinTls] = Remota(modo: null).Replace("mpv_app", "mpv_rol", StringComparison.Ordinal);

        var excepcion = Assert.Throws<InvalidOperationException>(() => Registrar(valores, esDesarrollo: false));

        Assert.Contains(sinTls, excepcion.Message, StringComparison.Ordinal);
        Assert.Contains("SSL Mode", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_desarrollo_no_se_exige_TLS()
    {
        // La composición sigue hasta el final: el TLS no es lo que la detiene.
        var servicios = Registrar(ConfiguracionRemota(modo: null), esDesarrollo: true);

        Assert.NotEmpty(servicios);
    }
}
