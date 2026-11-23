namespace MesaPartes.Application.Tests.Recursos;

/// <summary>T059: el archivo de contraseñas comunes cumple lo que registra <c>docs/licencias.md</c>.</summary>
public sealed class ContrasenasComunesTests
{
    private static readonly string[] Lineas = Leer();

    [Fact]
    public void El_archivo_tiene_las_72535_entradas_registradas_en_licencias()
    {
        Assert.Equal(72_535, Lineas.Length);
    }

    [Fact]
    public void Todas_las_entradas_tienen_entre_12_y_128_caracteres_y_estan_en_minusculas()
    {
        Assert.All(Lineas, linea =>
        {
            Assert.InRange(linea.Length, 12, 128);
            Assert.Equal(linea, linea.ToLowerInvariant());
        });
    }

    [Fact]
    public void No_hay_entradas_repetidas_ni_vacias()
    {
        Assert.Equal(Lineas.Length, Lineas.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(Lineas, string.IsNullOrWhiteSpace);
    }

    [Fact]
    public void Contiene_contrasenas_comunes_largas_conocidas()
    {
        Assert.Contains("123456789012", Lineas);
        Assert.Contains("1q2w3e4r5t6y", Lineas);
    }

    private static string[] Leer()
    {
        var carpeta = new DirectoryInfo(AppContext.BaseDirectory);
        while (carpeta is not null && !File.Exists(Path.Combine(carpeta.FullName, "MesaPartes.slnx")))
        {
            carpeta = carpeta.Parent;
        }

        var raiz = carpeta?.FullName ?? throw new InvalidOperationException("No se encontró MesaPartes.slnx.");
        return File.ReadAllLines(Path.Combine(raiz, "src", "MesaPartes.Application", "Recursos", "contrasenas-comunes.txt"));
    }
}
