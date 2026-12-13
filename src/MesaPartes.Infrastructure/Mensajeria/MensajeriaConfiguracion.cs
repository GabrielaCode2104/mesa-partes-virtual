using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Mensajeria.Falsos;
using MesaPartes.Infrastructure.TareasEnSegundoPlano;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>Registro de la mensajería: bandeja de salida, trabajo de envío y adaptadores (T052, T053).</summary>
public static class MensajeriaConfiguracion
{
    /// <summary>
    /// Registra la bandeja de salida y el trabajo. Con <paramref name="usarAdaptadoresFalsos"/> (desarrollo y pruebas) los
    /// envíos se guardan en memoria; sin ellos, los adaptadores reales de correo y SMS los registra
    /// <see cref="EnviadoresReales.AgregarEnviadoresReales"/> (T102, R-228). Un adaptador registrado después reemplaza al falso.
    /// </summary>
    public static IServiceCollection AgregarMensajeria(
        this IServiceCollection servicios, bool usarAdaptadoresFalsos, bool registrarPublicadorDeHangfire = true)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        servicios.AddScoped<IBandejaDeSalida, BandejaDeSalida>();
        servicios.AddScoped<EnvioDeMensajesJob>();
        servicios.AddScoped<BarridoDeMensajesJob>();
        servicios.AddScoped<LimpiezaDeRegistrosJob>();
        if (registrarPublicadorDeHangfire)
        {
            servicios.AddSingleton<IPublicadorDeEnvios, PublicadorDeEnvios>();
        }

        if (usarAdaptadoresFalsos)
        {
            servicios.TryAddSingleton<BuzonDeMensajesFalsos>();
            // GET /dev/mensajes depende del puerto: es el mismo buzón en el que escriben los adaptadores falsos.
            servicios.TryAddSingleton<IBuzonDeDesarrollo>(proveedor => proveedor.GetRequiredService<BuzonDeMensajesFalsos>());
            servicios.TryAddScoped<IEnviadorDeCorreo, EnviadorDeCorreoFalso>();
            servicios.TryAddScoped<IEnviadorDeSms, EnviadorDeSmsFalso>();
        }

        return servicios;
    }
}
