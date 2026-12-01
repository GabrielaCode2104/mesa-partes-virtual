using System.Security.Cryptography;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Soporte;

/// <summary>Colección que no corre en paralelo con otras: la prueba de aislamiento fija variables de entorno del proceso.</summary>
[CollectionDefinition(Nombre, DisableParallelization = true)]
public sealed class ColeccionDeAislamientoDeConfiguracion
{
    public const string Nombre = "AislamientoDeConfiguracion";
}

/// <summary>
/// La API que arrancan las pruebas no hereda de la máquina de quien las ejecuta los recursos de la nube (Redis de Upstash,
/// base de Hangfire en Neon) ni la elección del proveedor de claves. Antes de <see cref="AislamientoDeConfiguracion"/>, las
/// cadenas de T039 y T057 guardadas en los User Secrets llegaban a todas las pruebas de integración: la caché usaba Upstash,
/// arrancaba un servidor de Hangfire contra Neon y la resolución de un subdominio dejada por una prueba anterior hacía fallar
/// a otra con un 500 (violación de clave foránea al crear las claves de una institución que no existía en su base).
/// </summary>
[Collection(ColeccionDeAislamientoDeConfiguracion.Nombre)]
public sealed class AislamientoDeConfiguracionTests
{
    [Fact]
    public void La_API_de_prueba_no_hereda_Redis_ni_Hangfire_de_la_configuracion_de_la_maquina()
    {
        // Se simulan, con valores que no existen, las cadenas que una persona guarda en su máquina (User Secrets o entorno).
        var centinelas = new Dictionary<string, string>
        {
            ["ConnectionStrings__Redis"] = "redis-que-no-debe-usarse.invalid:6379,password=x,ssl=True",
            ["ConnectionStrings__Hangfire"] = "Host=hangfire-que-no-debe-usarse.invalid;Database=x;Username=x;Password=x",
            ["Cifrado__Proveedor"] = "KeyVault",
            ["Plataforma__Esquema"] = "http",
            ["Plataforma__Puerto"] = "57138",
        };
        foreach (var (nombre, valor) in centinelas)
        {
            Environment.SetEnvironmentVariable(nombre, valor);
        }

        try
        {
            var clave = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            const string Conexion = "Host=localhost;Port=1;Database=x;Username=u;Password=p";
            using var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(constructor =>
            {
                constructor.UseEnvironment("Development");
                constructor.Aislar();
                constructor.UseSetting("ConnectionStrings:Aplicacion", Conexion);
                constructor.UseSetting("ConnectionStrings:Cifrado", Conexion);
                constructor.UseSetting("Cifrado:ClaveMaestraLocal", clave);
                constructor.UseSetting("Auditoria:ClaveHuella", clave);
                constructor.UseSetting("Worker:SecretoOrigen", "secreto-de-prueba-que-no-es-real");
                constructor.UseSetting("Plataforma:DominioBase", "mesadepartesvirtual.win");
            });

            var configuracion = fabrica.Services.GetRequiredService<IConfiguration>();
            Assert.True(string.IsNullOrWhiteSpace(configuracion["ConnectionStrings:Redis"]));
            Assert.True(string.IsNullOrWhiteSpace(configuracion["ConnectionStrings:Hangfire"]));
            Assert.True(string.IsNullOrWhiteSpace(configuracion["Cifrado:Proveedor"]));

            // Los enlaces salen con el esquema y el puerto de producción, no con los de desarrollo local de la máquina.
            Assert.Equal(
                "https://admin.mesadepartesvirtual.win/invitacion#token=abcdefghijklmnopqrstuvwxyz",
                fabrica.Services.GetRequiredService<IConstructorDeEnlaces>().EnlaceDeInvitacion("admin", "abcdefghijklmnopqrstuvwxyz"));

            // Sin servidor de Hangfire y con la clave local: lo que la prueba espera.
            Assert.IsType<PublicadorDeEnviosInactivo>(fabrica.Services.GetRequiredService<IPublicadorDeEnvios>());
            Assert.IsType<EnvolturaLocalDeClaveMaestra>(fabrica.Services.GetRequiredService<IEnvolturaDeClaveMaestra>());
        }
        finally
        {
            foreach (var nombre in centinelas.Keys)
            {
                Environment.SetEnvironmentVariable(nombre, null);
            }
        }
    }

    [Fact]
    public void El_aislamiento_cubre_las_claves_que_apuntan_a_la_nube_y_al_proveedor_de_claves()
    {
        Assert.Contains("ConnectionStrings:Redis", AislamientoDeConfiguracion.ClavesAjenasALaPrueba);
        Assert.Contains("ConnectionStrings:Hangfire", AislamientoDeConfiguracion.ClavesAjenasALaPrueba);
        Assert.Contains(SeleccionDeProveedorDeClaves.ConfiguracionDelProveedor, AislamientoDeConfiguracion.ClavesAjenasALaPrueba);
        Assert.Throws<ArgumentNullException>(() => AislamientoDeConfiguracion.Aislar(null!));
    }
}
