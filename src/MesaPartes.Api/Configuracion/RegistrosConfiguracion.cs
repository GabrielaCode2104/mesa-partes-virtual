namespace MesaPartes.Api.Configuracion;

/// <summary>
/// Privacidad en los registros (T358, RNF-28, enmienda 8). En <c>Trace</c>, ASP.NET Core MVC registra los argumentos de cada
/// acción con su <c>ToString()</c>, y los contratos sin <c>ToString</c> propio (por ejemplo, el inicio de sesión) dejan ver el DNI
/// y la contraseña. Por eso el nivel mínimo de <c>Microsoft.AspNetCore.Mvc*</c> se fija aquí en <c>Information</c> para todos
/// los proveedores y en todos los entornos. Se aplica como <c>PostConfigure</c>: corre después de las reglas de la
/// configuración (<c>appsettings</c>, variables de entorno) y del código, y otra vez cada vez que la configuración se recarga.
/// Las demás categorías siguen configurables para diagnosticar.
/// </summary>
public static class RegistrosConfiguracion
{
    /// <summary>Prefijo de las categorías de MVC (incluye <c>Infrastructure</c>, <c>ModelBinding</c> y las demás).</summary>
    public const string CategoriaDeMvc = "Microsoft.AspNetCore.Mvc";

    /// <summary>Nivel mínimo que ninguna regla puede bajar en las categorías de MVC.</summary>
    public const LogLevel NivelMinimoDeMvc = LogLevel.Information;

    public static ILoggingBuilder FijarNivelMinimoDeMvc(this ILoggingBuilder registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        registro.Services.PostConfigure<LoggerFilterOptions>(Fijar);
        return registro;
    }

    /// <summary>
    /// Sube a <see cref="NivelMinimoDeMvc"/> toda regla que pueda elegirse para una categoría de MVC antes que la propia, y agrega
    /// la propia (<see cref="CategoriaDeMvc"/>) para las reglas generales y para cada proveedor que tenga reglas: el selector de
    /// reglas prefiere la del proveedor y, entre iguales, la categoría más larga, así que una regla más corta queda vencida.
    /// </summary>
    internal static void Fijar(LoggerFilterOptions opciones)
    {
        var reglas = opciones.Rules.ToList();
        opciones.Rules.Clear();
        foreach (var regla in reglas)
        {
            opciones.Rules.Add(PuedeVencerALaPropia(regla.CategoryName)
                ? new LoggerFilterRule(regla.ProviderName, regla.CategoryName, Subir(regla.LogLevel), regla.Filter)
                : regla);
        }

        var proveedores = reglas.Select(r => r.ProviderName).Append(null).Distinct(StringComparer.Ordinal);
        foreach (var proveedor in proveedores)
        {
            var yaEsta = reglas.Exists(r =>
                string.Equals(r.ProviderName, proveedor, StringComparison.Ordinal)
                && string.Equals(r.CategoryName, CategoriaDeMvc, StringComparison.OrdinalIgnoreCase));
            if (!yaEsta)
            {
                opciones.Rules.Add(new LoggerFilterRule(proveedor, CategoriaDeMvc, NivelMinimoDeMvc, null));
            }
        }
    }

    /// <summary>
    /// Una regla gana a la propia si su categoría es al menos igual de larga y puede coincidir con alguna categoría de MVC: las
    /// que empiezan con el prefijo y las que llevan comodín y son compatibles con él (por ejemplo, <c>*.ControllerActionInvoker</c>).
    /// </summary>
    private static bool PuedeVencerALaPropia(string? categoria)
    {
        if (categoria is null || categoria.Length < CategoriaDeMvc.Length)
        {
            return false;
        }

        var comodin = categoria.IndexOf('*', StringComparison.Ordinal);
        if (comodin < 0)
        {
            return categoria.StartsWith(CategoriaDeMvc, StringComparison.OrdinalIgnoreCase);
        }

        var antes = categoria[..comodin];
        return antes.StartsWith(CategoriaDeMvc, StringComparison.OrdinalIgnoreCase)
            || CategoriaDeMvc.StartsWith(antes, StringComparison.OrdinalIgnoreCase);
    }

    private static LogLevel Subir(LogLevel? nivel) => nivel is { } valor && valor > NivelMinimoDeMvc ? valor : NivelMinimoDeMvc;
}
