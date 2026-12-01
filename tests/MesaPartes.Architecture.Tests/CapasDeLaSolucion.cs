using System.Reflection;

namespace MesaPartes.Architecture.Tests;

/// <summary>
/// Ensamblados de las cuatro capas y utilidades compartidas por las reglas de arquitectura.
/// Se cargan por nombre porque las capas aún pueden no tener tipos (se llenan en tareas posteriores).
/// </summary>
internal static class CapasDeLaSolucion
{
    public const string Domain = "MesaPartes.Domain";
    public const string Application = "MesaPartes.Application";
    public const string Infrastructure = "MesaPartes.Infrastructure";
    public const string Api = "MesaPartes.Api";

    public static Assembly Cargar(string nombre) => Assembly.Load(nombre);

    /// <summary>Nombres de los ensamblados que referencia directamente la capa indicada.</summary>
    public static IReadOnlyList<string> Referencias(string capa) =>
        Cargar(capa).GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

    /// <summary>Raíz del repositorio: la carpeta que contiene MesaPartes.slnx.</summary>
    public static string RaizDelRepositorio()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        return carpeta?.FullName
            ?? throw new InvalidOperationException("No se encontró MesaPartes.slnx desde " + AppContext.BaseDirectory);
    }

    /// <summary>Archivos .cs de código de producción (src/), sin bin ni obj.</summary>
    public static IEnumerable<string> ArchivosDeCodigoFuente(string? capa = null)
    {
        var raiz = Path.Combine(RaizDelRepositorio(), "src");
        var origen = capa is null ? raiz : Path.Combine(raiz, capa);
        var separador = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(origen, "*.cs", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{separador}bin{separador}") && !a.Contains($"{separador}obj{separador}"));
    }
}
