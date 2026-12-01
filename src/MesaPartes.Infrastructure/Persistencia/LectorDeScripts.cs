using System.Reflection;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Lee los scripts SQL de <c>Persistencia/Scripts</c> que viajan dentro del ensamblado como recursos incrustados, para
/// que una migración los ejecute sin depender de la ubicación de los archivos en el servidor (T038). También viaja
/// <c>roles.sql</c> (T142): lo aplica el comando <c>--preparar-base-de-datos</c> en desarrollo, y en Neon lo ejecuta el
/// propietario de la base (T039).
/// </summary>
public static class LectorDeScripts
{
    /// <summary>Contenido del script indicado (por ejemplo <c>resolver_subdominio.sql</c>).</summary>
    public static string Leer(string nombre)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);

        var ensamblado = typeof(LectorDeScripts).Assembly;
        var recurso = ensamblado.GetManifestResourceNames()
            .SingleOrDefault(r => r.EndsWith("." + nombre, StringComparison.Ordinal))
            ?? throw new FileNotFoundException($"El script {nombre} no está incrustado en el ensamblado.");

        using var flujo = ensamblado.GetManifestResourceStream(recurso)
            ?? throw new FileNotFoundException($"No se pudo abrir el script {nombre}.");
        using var lector = new StreamReader(flujo);
        return lector.ReadToEnd();
    }
}
