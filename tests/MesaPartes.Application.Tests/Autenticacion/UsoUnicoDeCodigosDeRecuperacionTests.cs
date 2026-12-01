using MesaPartes.Application.Autenticacion;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T108 (FR-023): un código de recuperación se canjea una sola vez y no afecta a los demás.</summary>
public sealed class UsoUnicoDeCodigosDeRecuperacionTests
{
    private static readonly IReadOnlyList<string> Almacenados = ["indice-a", "indice-b", "indice-c"];

    [Fact]
    public void Canjear_un_codigo_lo_quita_y_deja_los_demas()
    {
        var restantes = CodigosDeRecuperacion.Consumir(Almacenados, "indice-b");

        Assert.NotNull(restantes);
        Assert.Equal(["indice-a", "indice-c"], restantes);
    }

    [Fact]
    public void El_mismo_codigo_no_se_puede_canjear_dos_veces()
    {
        var primera = CodigosDeRecuperacion.Consumir(Almacenados, "indice-a")!;

        Assert.Null(CodigosDeRecuperacion.Consumir(primera, "indice-a"));
    }

    [Fact]
    public void Un_codigo_inventado_no_se_acepta()
    {
        Assert.Null(CodigosDeRecuperacion.Consumir(Almacenados, "indice-z"));
        Assert.Null(CodigosDeRecuperacion.Consumir([], "indice-a"));
    }

    [Fact]
    public void La_comparacion_distingue_mayusculas_porque_el_indice_ya_esta_normalizado()
    {
        Assert.Null(CodigosDeRecuperacion.Consumir(Almacenados, "INDICE-A"));
    }

    [Fact]
    public void Canjear_no_modifica_la_lista_recibida()
    {
        var copia = Almacenados.ToList();

        _ = CodigosDeRecuperacion.Consumir(Almacenados, "indice-a");

        Assert.Equal(copia, Almacenados);
    }

    [Fact]
    public void Con_los_10_codigos_generados_se_pueden_canjear_uno_a_uno_hasta_agotarlos()
    {
        IReadOnlyList<string> restantes = [.. CodigosDeRecuperacion.Generar().Select(CodigosDeRecuperacion.Normalizar)];

        foreach (var codigo in restantes.ToList())
        {
            restantes = CodigosDeRecuperacion.Consumir(restantes, codigo)!;
            Assert.NotNull(restantes);
        }

        Assert.Empty(restantes);
    }
}
