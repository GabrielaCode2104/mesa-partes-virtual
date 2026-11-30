using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Autenticacion;

/// <summary>T114 (FR-023, FR-040): quién puede restablecer el segundo factor de quién y con qué referencia.</summary>
public sealed class ReglasDeRestablecimientoTests
{
    private const string Referencia = "SOL-2026-0042";

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  SOL-1  ", "SOL-1")]
    public void La_referencia_se_recorta_y_si_queda_vacia_es_nula(string? entrada, string? esperado)
    {
        Assert.Equal(esperado, ReglasDeRestablecimiento.NormalizarReferencia(entrada));
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public void Para_el_personal_la_referencia_es_opcional(string rol)
    {
        Assert.Null(ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(rol, null));
        Assert.Null(ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(rol, Referencia));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Para_un_administrado_la_referencia_es_obligatoria(string? referencia)
    {
        var error = ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(Roles.Administrado, referencia);

        Assert.NotNull(error);
        Assert.Equal("validacion", error.Codigo);
        Assert.Equal(TipoDeError.Validacion, error.Tipo);
    }

    [Fact]
    public void Un_administrado_con_referencia_se_acepta()
    {
        Assert.Null(ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(Roles.Administrado, Referencia));
    }

    [Theory]
    [InlineData(Roles.AdministradorDeInstitucion)]
    [InlineData(Roles.Superadministrador)]
    public void No_aplica_al_administrador_de_la_institucion_ni_al_superadministrador_aunque_haya_referencia(string rol)
    {
        var error = ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(rol, Referencia);

        Assert.NotNull(error);
        Assert.Equal("accion_no_permitida", error.Codigo);
        Assert.Equal(TipoDeError.Prohibido, error.Tipo);
    }

    [Fact]
    public void La_referencia_no_puede_superar_los_200_caracteres_para_nadie()
    {
        var larga = new string('x', ReglasDeRestablecimiento.LongitudMaximaDeLaReferencia + 1);
        var justa = new string('x', ReglasDeRestablecimiento.LongitudMaximaDeLaReferencia);

        Assert.Equal("validacion", ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(Roles.MesaDePartes, larga)!.Codigo);
        Assert.Equal("validacion", ReglasDeRestablecimiento.ValidarParaPlataforma(larga)!.Codigo);
        Assert.Null(ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(Roles.MesaDePartes, justa));
        Assert.Null(ReglasDeRestablecimiento.ValidarParaPlataforma(justa));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void La_plataforma_exige_siempre_la_referencia(string? referencia)
    {
        var error = ReglasDeRestablecimiento.ValidarParaPlataforma(referencia);

        Assert.NotNull(error);
        Assert.Equal("validacion", error.Codigo);
    }

    [Fact]
    public void La_plataforma_acepta_una_referencia()
    {
        Assert.Null(ReglasDeRestablecimiento.ValidarParaPlataforma(Referencia));
    }

    // T156 (P074, FR-040 d): con varios administradores la plataforma no restablece a ninguno.
    [Fact]
    public void Con_varios_administradores_el_error_es_un_conflicto_que_remite_a_otro_administrador_de_la_institucion()
    {
        var error = ReglasDeRestablecimiento.VariosAdministradores;

        Assert.Equal(TipoDeError.Conflicto, error.Tipo);
        Assert.Equal("varios_administradores", error.Codigo);
        Assert.Contains("otro administrador de la institución", error.Mensaje);
        Assert.Contains("panel", error.Mensaje);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(5, true)]
    public void La_plataforma_solo_restablece_con_un_unico_administrador_activo(int administradoresActivos, bool debeRechazar)
    {
        Assert.Equal(debeRechazar, ReglasDeRestablecimiento.ExigeQueLoHagaOtroAdministrador(administradoresActivos));
    }
}
