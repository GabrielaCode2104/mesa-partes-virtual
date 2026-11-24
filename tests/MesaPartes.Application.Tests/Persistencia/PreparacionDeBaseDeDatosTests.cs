using System.Security.Cryptography;
using MesaPartes.Infrastructure;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Application.Tests.Persistencia;

/// <summary>
/// T142 (R-02, R-14): la configuración del comando que prepara la base de datos de Aspire y la garantía de que la API nunca
/// usa la cadena de un superusuario. Los mensajes nombran la configuración que falta, nunca su valor.
/// </summary>
public class PreparacionDeBaseDeDatosTests
{
    private const string Administracion = "Host=localhost;Port=5432;Database=mesapartes;Username=postgres;Password=clave-del-superusuario-1234";

    private static readonly string[] ClavesDeContrasenas =
    [
        "BaseDeDatos:ContrasenaMigrador",
        "BaseDeDatos:ContrasenaAplicacion",
        "BaseDeDatos:ContrasenaHangfire",
        "BaseDeDatos:ContrasenaCifrado",
    ];

    private static Dictionary<string, string?> Valida() => new()
    {
        [PreparadorDeBaseDeDatos.ConfiguracionDeLaCadenaDeAdministracion] = Administracion,
        [ClavesDeContrasenas[0]] = "contrasena-del-migrador-0001",
        [ClavesDeContrasenas[1]] = "contrasena-de-la-aplicacion-0002",
        [ClavesDeContrasenas[2]] = "contrasena-de-hangfire-0003",
        [ClavesDeContrasenas[3]] = "contrasena-del-cifrado-0004",
    };

    private static IConfiguration Config(Dictionary<string, string?> valores)
        => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    private static async Task<(int Codigo, string Salida, string Error)> EjecutarAsync(Dictionary<string, string?> valores)
    {
        using var salida = new StringWriter();
        using var error = new StringWriter();
        var codigo = await PreparadorDeBaseDeDatos.EjecutarAsync(Config(valores), salida, error, TestContext.Current.CancellationToken);
        return (codigo, salida.ToString(), error.ToString());
    }

    // ---------- Configuración del comando (se valida antes de conectarse) ----------

    [Fact]
    public async Task Sin_la_cadena_de_administracion_falla_nombrando_la_configuracion()
    {
        var valores = Valida();
        valores.Remove(PreparadorDeBaseDeDatos.ConfiguracionDeLaCadenaDeAdministracion);

        var (codigo, salida, error) = await EjecutarAsync(valores);

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains(PreparadorDeBaseDeDatos.ConfiguracionDeLaCadenaDeAdministracion, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Si_falta_la_contrasena_de_un_rol_falla_nombrando_su_configuracion(int rol)
    {
        var valores = Valida();
        valores.Remove(ClavesDeContrasenas[rol]);

        var (codigo, salida, error) = await EjecutarAsync(valores);

        Assert.Equal(1, codigo);
        Assert.Empty(salida);
        Assert.Contains(ClavesDeContrasenas[rol], error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_contrasena_demasiado_corta_se_rechaza_sin_mostrarla()
    {
        var valores = Valida();
        valores[ClavesDeContrasenas[1]] = "corta";

        var (codigo, _, error) = await EjecutarAsync(valores);

        Assert.Equal(1, codigo);
        Assert.Contains(ClavesDeContrasenas[1], error, StringComparison.Ordinal);
        Assert.Contains(PreparadorDeBaseDeDatos.LongitudMinimaDeContrasena.ToString(System.Globalization.CultureInfo.InvariantCulture), error, StringComparison.Ordinal);
        Assert.DoesNotContain("corta", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Las_contrasenas_repetidas_se_rechazan_sin_mostrarlas()
    {
        var valores = Valida();
        valores[ClavesDeContrasenas[2]] = valores[ClavesDeContrasenas[0]];

        var (codigo, _, error) = await EjecutarAsync(valores);

        Assert.Equal(1, codigo);
        Assert.Contains("distinta", error, StringComparison.Ordinal);
        Assert.DoesNotContain(valores[ClavesDeContrasenas[0]]!, error, StringComparison.Ordinal);
    }

    [Fact]
    public void Las_contrasenas_validas_se_leen_en_el_orden_de_los_roles()
    {
        var contrasenas = PreparadorDeBaseDeDatos.LeerContrasenas(Config(Valida()));

        Assert.Equal(
            ["mpv_migrador", "mpv_app", "mpv_hangfire", "mpv_cifrado"],
            contrasenas.Pares.Select(par => par.Rol));
        Assert.Equal("contrasena-de-la-aplicacion-0002", contrasenas.Aplicacion);
        Assert.Equal(Administracion, PreparadorDeBaseDeDatos.LeerCadenaDeAdministracion(Config(Valida())));
    }

    [Fact]
    public async Task El_comando_rechaza_argumentos_nulos()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => PreparadorDeBaseDeDatos.EjecutarAsync(null!, TextWriter.Null, TextWriter.Null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => PreparadorDeBaseDeDatos.EjecutarAsync(Config(Valida()), null!, TextWriter.Null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => PreparadorDeBaseDeDatos.EjecutarAsync(Config(Valida()), TextWriter.Null, null!, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(
            () => PreparadorDeBaseDeDatos.PrepararAsync(" ", new ContrasenasDeLosRoles("a", "b", "c", "d"), TestContext.Current.CancellationToken));
    }

    // ---------- La API nunca usa la cadena de un superusuario ----------

    private static Dictionary<string, string?> ConfiguracionDeLaApi() => new()
    {
        ["Cifrado:ClaveMaestraLocal"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Auditoria:ClaveHuella"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        ["Plataforma:DominioBase"] = "mpv.localhost",
        ["ConnectionStrings:Aplicacion"] = "Host=localhost;Database=mesapartes;Username=mpv_app;Password=x",
        ["ConnectionStrings:Cifrado"] = "Host=localhost;Database=mesapartes;Username=mpv_cifrado;Password=x",
    };

    private static void RegistrarApi(Dictionary<string, string?> valores)
        => new ServiceCollection().AgregarInfraestructura(Config(valores), esDesarrollo: true, "Development");

    [Fact]
    public void La_API_no_usa_la_cadena_del_superusuario_de_Aspire_como_respaldo()
    {
        var valores = ConfiguracionDeLaApi();
        valores.Remove("ConnectionStrings:Aplicacion");
        valores["ConnectionStrings:mesapartes"] = Administracion; // lo único que Aspire daría al recurso de la base de datos

        var excepcion = Assert.Throws<InvalidOperationException>(() => RegistrarApi(valores));

        Assert.Contains("ConnectionStrings:Aplicacion", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("clave-del-superusuario", excepcion.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ConnectionStrings:Aplicacion")]
    [InlineData("ConnectionStrings:Cifrado")]
    [InlineData("ConnectionStrings:Hangfire")]
    public void Una_cadena_con_el_superusuario_postgres_impide_el_arranque_de_la_API(string clave)
    {
        var valores = ConfiguracionDeLaApi();
        valores[clave] = Administracion;

        var excepcion = Assert.Throws<InvalidOperationException>(() => RegistrarApi(valores));

        Assert.Contains(clave, excepcion.Message, StringComparison.Ordinal);
        Assert.Contains("superusuario", excepcion.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("clave-del-superusuario", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Con_las_cadenas_de_los_roles_de_la_aplicacion_el_registro_de_la_API_funciona()
    {
        var valores = ConfiguracionDeLaApi();
        valores["ConnectionStrings:Hangfire"] = "Host=localhost;Database=mesapartes;Username=mpv_hangfire;Password=x";

        var excepcion = Record.Exception(() => RegistrarApi(valores));

        Assert.Null(excepcion);
    }
}
