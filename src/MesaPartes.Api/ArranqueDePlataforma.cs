using MesaPartes.Application.Administracion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Api;

/// <summary>
/// Comando de configuración inicial de un solo uso (T065, FR-044, R-19, P026): crea las invitaciones de los dos
/// superadministradores iniciales desde <c>Plataforma:SuperadministradoresIniciales</c>. No es un endpoint: se ejecuta con
/// <c>dotnet MesaPartes.Api.dll --configuracion-inicial</c> y termina el proceso. Falla sin crear nada si ya existe un
/// superadministrador o si la configuración no tiene exactamente dos correos distintos y válidos.
/// </summary>
public static class ArranqueDePlataforma
{
    /// <summary>Argumento de línea de comandos que activa el comando.</summary>
    public const string Argumento = "--configuracion-inicial";

    public static async Task<Resultado> EjecutarAsync(IServiceProvider servicios, string? correos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        var personas = ConfiguracionInicial.Analizar(correos);
        if (personas.EsFallo)
        {
            return Resultado.Fallo(personas.Error!);
        }

        await using var ambito = servicios.CreateAsyncScope();
        ambito.ServiceProvider.GetRequiredService<IFijadorDeContexto>().FijarPlataforma();
        var creadas = await ambito.ServiceProvider.GetRequiredService<IInvitaciones>()
            .CrearInvitacionesInicialesAsync(personas.Valor, cancelacion);
        return creadas.EsFallo ? Resultado.Fallo(creadas.Error!) : Resultado.Exito();
    }
}
