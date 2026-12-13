using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;

namespace MesaPartes.Application.Tests.Persistencia;

/// <summary>
/// T452 (enmienda 24, R-227): validación de la cadena del modo <c>--migrar</c>. Solo migra el rol <c>mpv_migrador</c>, con TLS
/// obligatorio si el servidor no es local, y los mensajes nombran la configuración sin mostrar la contraseña ni el servidor.
/// </summary>
public class MigradorDeProduccionTests
{
    private const string Contrasena = "contrasena-del-migrador-en-neon-5678";

    private static IConfiguration Config(string? cadena)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(cadena is null ? [] : new Dictionary<string, string?> { ["ConnectionStrings:Migrador"] = cadena })
            .Build();

    private static string Neon(string usuario = "mpv_migrador", string modo = "VerifyFull")
        => $"Host=ep-ejemplo-123456.us-east-1.aws.neon.tech;Database=mesapartes_entrega;Username={usuario};Password={Contrasena};SSL Mode={modo}";

    [Fact]
    public void Con_el_migrador_y_TLS_obligatorio_la_cadena_se_acepta()
    {
        Assert.Equal(Neon(), MigradorDeProduccion.LeerCadena(Config(Neon())));
    }

    [Fact]
    public void Un_servidor_local_no_exige_TLS()
    {
        var local = "Host=localhost;Port=5432;Database=prueba;Username=mpv_migrador;Password=x";

        Assert.Equal(local, MigradorDeProduccion.LeerCadena(Config(local)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sin_la_cadena_falla_nombrando_la_configuracion(string? cadena)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => MigradorDeProduccion.LeerCadena(Config(cadena)));

        Assert.Contains("ConnectionStrings:Migrador", excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mpv_app")]
    [InlineData("postgres")]
    [InlineData("neondb_owner")]
    [InlineData("MPV_MIGRADOR_2")]
    public void Solo_migra_el_rol_mpv_migrador(string usuario)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => MigradorDeProduccion.LeerCadena(Config(Neon(usuario))));

        Assert.Contains("mpv_migrador", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Disable")]
    [InlineData("Prefer")]
    public void Un_servidor_remoto_sin_TLS_obligatorio_se_rechaza_sin_mostrar_la_cadena(string modo)
    {
        var excepcion = Assert.Throws<InvalidOperationException>(() => MigradorDeProduccion.LeerCadena(Config(Neon(modo: modo))));

        Assert.Contains("ConnectionStrings:Migrador", excepcion.Message, StringComparison.Ordinal);
        Assert.Contains("SSL Mode", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Contrasena, excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("neon.tech", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_comando_sin_configuracion_termina_con_1_y_el_motivo_en_la_salida_de_error()
    {
        using var salida = new StringWriter();
        using var error = new StringWriter();

        var codigo = await MigradorDeProduccion.EjecutarAsync(Config(null), salida, error, TestContext.Current.CancellationToken);

        Assert.Equal(1, codigo);
        Assert.Contains("ConnectionStrings:Migrador", error.ToString(), StringComparison.Ordinal);
        Assert.Empty(salida.ToString());
    }
}
