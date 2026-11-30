using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T108 (FR-021, FR-022, FR-043): el segundo factor es opcional para el administrado y obligatorio para el resto.</summary>
public sealed class ReglasDeSegundoFactorTests
{
    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.AdministradorDeInstitucion)]
    [InlineData(Roles.Superadministrador)]
    public void Es_obligatorio_para_el_personal_y_el_superadministrador_y_no_pueden_desactivarlo(string rol)
    {
        Assert.True(ReglasDeSegundoFactor.EsObligatorio(rol));
        Assert.False(ReglasDeSegundoFactor.PuedeDesactivarlo(rol));
    }

    [Fact]
    public void Es_opcional_para_el_administrado_que_puede_desactivarlo()
    {
        Assert.False(ReglasDeSegundoFactor.EsObligatorio(Roles.Administrado));
        Assert.True(ReglasDeSegundoFactor.PuedeDesactivarlo(Roles.Administrado));
    }

    [Fact]
    public void Todo_rol_conocido_es_obligatorio_salvo_el_administrado()
    {
        foreach (var rol in Roles.Todos)
        {
            Assert.Equal(rol != Roles.Administrado, ReglasDeSegundoFactor.EsObligatorio(rol));
        }
    }

    [Fact]
    public void Un_rol_desconocido_se_trata_como_obligatorio_por_prudencia()
    {
        Assert.True(ReglasDeSegundoFactor.EsObligatorio("rol-inventado"));
    }
}
