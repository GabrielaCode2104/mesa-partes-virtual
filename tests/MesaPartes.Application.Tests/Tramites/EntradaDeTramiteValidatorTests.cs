using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Tramites;

/// <summary>T227 (RNF-16, FR-203): la forma de la entrada de un trámite da un código por campo, que la interfaz usa para mover el foco.</summary>
public sealed class EntradaDeTramiteValidatorTests
{
    private static readonly EntradaDeTramiteValidator Validador = new();

    private static EntradaDeTramite Valida() => new(
        "Constancia de estudios", "Documento que acredita los estudios.", "15.00", 3, Guid.NewGuid(),
        [new NuevoRequisito("Partida", true, ModalidadDeRequisito.Adjuntar, "Partida de nacimiento", CondicionDeRequisito.Siempre)],
        [new NuevoPaso(Guid.NewGuid(), AccionDePaso.RevisarVistoBueno)], false);

    private static IReadOnlyList<(string Campo, string Codigo)> Errores(EntradaDeTramite entrada)
        => [.. Validador.Validate(entrada).Errors.Select(e => (e.PropertyName, e.ErrorCode))];

    [Fact]
    public void Una_entrada_valida_no_tiene_errores()
    {
        Assert.Empty(Errores(Valida()));
    }

    [Fact]
    public void Cada_campo_incorrecto_da_su_propio_codigo()
    {
        var entrada = Valida() with { Nombre = "ab", Descripcion = " ", Costo = "15", PlazoDiasHabiles = 0, AreaId = Guid.Empty };

        var errores = Errores(entrada);

        Assert.Contains(("Nombre", "longitud_invalida"), errores);
        Assert.Contains(("Descripcion", "longitud_invalida"), errores);
        Assert.Contains(("Costo", "formato_invalido"), errores);
        Assert.Contains(("PlazoDiasHabiles", "valor_invalido"), errores);
        Assert.Contains(("AreaId", "requerido"), errores);
    }

    [Fact]
    public void Sin_requisitos_el_error_se_llama_sin_requisitos_y_sin_ruta_sin_ruta()
    {
        var errores = Errores(Valida() with { Requisitos = [], Ruta = [] });

        Assert.Contains(("Requisitos", "sin_requisitos"), errores);
        Assert.Contains(("Ruta", "sin_ruta"), errores);
    }

    [Fact]
    public void Los_errores_de_un_requisito_o_de_un_paso_indican_su_posicion_y_nunca_el_valor()
    {
        var entrada = Valida() with
        {
            Requisitos = [new NuevoRequisito(" ", true, "pdf", null, "a_veces"), new NuevoRequisito("Boleta", true, ModalidadDeRequisito.Adjuntar, " ", CondicionDeRequisito.Siempre)],
            Ruta = [new NuevoPaso(Guid.Empty, "archivar")],
        };

        var errores = Errores(entrada);

        Assert.Contains(("Requisitos[0].Texto", "longitud_invalida"), errores);
        Assert.Contains(("Requisitos[0].Modalidad", "valor_invalido"), errores);
        Assert.Contains(("Requisitos[0].Condicion", "valor_invalido"), errores);
        Assert.Contains(("Requisitos[1].NombreDocumento", "longitud_invalida"), errores);
        Assert.Contains(("Ruta[0].AreaId", "requerido"), errores);
        Assert.Contains(("Ruta[0].Accion", "valor_invalido"), errores);
        Assert.DoesNotContain(errores, e => e.Codigo.Contains("archivar", StringComparison.Ordinal));
    }

    [Fact]
    public void Un_requisito_de_declarar_no_exige_nombre_de_documento()
    {
        var entrada = Valida() with { Requisitos = [new NuevoRequisito("Declaro que es cierto.", true, ModalidadDeRequisito.Declarar, null, CondicionDeRequisito.Siempre)] };

        Assert.Empty(Errores(entrada));
    }
}
