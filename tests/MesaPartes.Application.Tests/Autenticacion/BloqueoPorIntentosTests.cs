using MesaPartes.Application.Compartido;
using MesaPartes.Infrastructure.Identidad;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T108 (FR-020, R-06): el bloqueo es de 5 intentos fallidos durante 15 minutos y sale de la configuración.</summary>
public sealed class BloqueoPorIntentosTests
{
    [Fact]
    public void Los_valores_por_defecto_son_5_intentos_y_15_minutos()
    {
        var opciones = new SeguridadOptions();

        Assert.Equal(5, opciones.IntentosFallidosParaBloquear);
        Assert.Equal(TimeSpan.FromMinutes(15), opciones.DuracionDelBloqueo);
    }

    [Fact]
    public void Identity_se_configura_con_el_limite_y_la_duracion_de_la_configuracion_de_seguridad()
    {
        var opciones = new SeguridadOptions { IntentosFallidosParaBloquear = 3, DuracionDelBloqueo = TimeSpan.FromMinutes(7) };
        var servicios = new ServiceCollection();
        servicios.AgregarIdentidad(opciones);
        using var proveedor = servicios.BuildServiceProvider();

        var identity = proveedor.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>().Value;

        Assert.Equal(3, identity.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(7), identity.Lockout.DefaultLockoutTimeSpan);
    }

    [Fact]
    public void Con_la_configuracion_por_defecto_Identity_bloquea_a_los_5_intentos_durante_15_minutos()
    {
        var servicios = new ServiceCollection();
        servicios.AgregarIdentidad(new SeguridadOptions());
        using var proveedor = servicios.BuildServiceProvider();

        var identity = proveedor.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityOptions>>().Value;

        Assert.Equal(5, identity.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), identity.Lockout.DefaultLockoutTimeSpan);
    }
}
