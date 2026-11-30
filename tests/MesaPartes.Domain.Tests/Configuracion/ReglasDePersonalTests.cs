using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Domain.Tests.Configuracion;

/// <summary>T118 (FR-027, FR-028, FR-029): reglas de rol y área del personal y de las áreas.</summary>
public sealed class ReglasDePersonalTests
{
    private static readonly Guid Area = Guid.CreateVersion7();

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.AdministradorDeInstitucion)]
    public void El_area_es_opcional_para_los_roles_que_no_son_responsable_de_area(string rol)
    {
        Assert.Null(ReglasDePersonal.Validar(rol, null));
        Assert.Null(ReglasDePersonal.Validar(rol, Area));
    }

    [Fact]
    public void El_responsable_de_area_exige_un_area()
    {
        var error = ReglasDePersonal.Validar(Roles.ResponsableDeArea, null);

        Assert.NotNull(error);
        Assert.Equal("validacion", error.Codigo);
        Assert.Contains("área", error.Mensaje, StringComparison.OrdinalIgnoreCase);
        Assert.Null(ReglasDePersonal.Validar(Roles.ResponsableDeArea, Area));
    }

    [Theory]
    [InlineData(Roles.Administrado)]
    [InlineData(Roles.Superadministrador)]
    [InlineData("rol_inventado")]
    [InlineData("")]
    public void Solo_los_cuatro_roles_de_personal_se_pueden_asignar(string rol)
    {
        var error = ReglasDePersonal.Validar(rol, Area);

        Assert.NotNull(error);
        Assert.Equal("validacion", error.Codigo);
    }

    [Fact]
    public void Un_perfil_pasa_de_invitado_a_activo_y_de_activo_a_de_baja_y_conserva_su_historial()
    {
        var perfil = PerfilPersonal.Invitar(Guid.CreateVersion7(), Guid.CreateVersion7(), Roles.MesaDePartes, null);
        Assert.Equal(EstadoDePerfil.Invitado, perfil.Estado);
        Assert.False(perfil.PuedeIniciarSesion);

        perfil.Activar();
        Assert.Equal(EstadoDePerfil.Activo, perfil.Estado);
        Assert.True(perfil.PuedeIniciarSesion);

        perfil.DarDeBaja();
        Assert.Equal(EstadoDePerfil.DeBaja, perfil.Estado);
        Assert.False(perfil.PuedeIniciarSesion);
    }

    [Fact]
    public void Un_perfil_de_baja_no_vuelve_a_activarse_sin_una_invitacion_nueva()
    {
        var perfil = PerfilPersonal.Invitar(Guid.CreateVersion7(), Guid.CreateVersion7(), Roles.Director, null);
        perfil.Activar();
        perfil.DarDeBaja();

        Assert.Throws<InvalidOperationException>(perfil.Activar);
    }

    [Fact]
    public void Se_puede_cambiar_el_rol_y_el_area_validando_la_regla()
    {
        var perfil = PerfilPersonal.Invitar(Guid.CreateVersion7(), Guid.CreateVersion7(), Roles.MesaDePartes, null);

        Assert.True(perfil.Modificar(Roles.ResponsableDeArea, Area).EsExito);
        Assert.Equal(Roles.ResponsableDeArea, perfil.Rol);
        Assert.Equal(Area, perfil.AreaId);

        var sinArea = perfil.Modificar(Roles.ResponsableDeArea, null);
        Assert.True(sinArea.EsFallo);
        Assert.Equal(Roles.ResponsableDeArea, perfil.Rol);
        Assert.Equal(Area, perfil.AreaId);
    }

    [Theory]
    [InlineData("Mesa de Partes", true)]
    [InlineData("AB", true)]
    [InlineData("A", false)]
    [InlineData("  ", false)]
    [InlineData("", false)]
    public void El_nombre_del_area_tiene_entre_2_y_100_caracteres(string nombre, bool valido)
    {
        Assert.Equal(valido, Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), nombre, null).EsExito);
    }

    [Fact]
    public void El_nombre_y_la_descripcion_tienen_limites_y_se_recortan()
    {
        Assert.True(Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), new string('a', 100), null).EsExito);
        Assert.True(Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), new string('a', 101), null).EsFallo);
        Assert.True(Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), "Archivo", new string('d', 301)).EsFallo);
        var area = Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), "  Archivo  ", "  Documentos  ").Valor!;
        Assert.Equal("Archivo", area.Nombre);
        Assert.Equal("Documentos", area.Descripcion);
        Assert.True(area.Activa);
    }

    [Fact]
    public void Un_area_se_desactiva_y_no_se_borra()
    {
        var area = Domain.Configuracion.Area.Crear(Guid.CreateVersion7(), "Archivo", null).Valor!;

        area.Desactivar();

        Assert.False(area.Activa);
    }

    [Fact]
    public void Los_nombres_de_area_se_comparan_sin_distinguir_mayusculas_ni_espacios_en_los_extremos()
    {
        Assert.True(Domain.Configuracion.Area.MismoNombre("Mesa de Partes", "  mesa DE partes "));
        Assert.False(Domain.Configuracion.Area.MismoNombre("Mesa de Partes", "Archivo"));
    }
}
