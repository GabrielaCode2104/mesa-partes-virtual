using MesaPartes.Application.Administracion;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Tests.Administracion;

/// <summary>T123 (FR-023, FR-028, FR-029, FR-048): reglas puras de personal, acceso, activación de cuenta existente y búsqueda por DNI.</summary>
public sealed class ReglasDeAdministracionTests
{
    // ---------- orden de la lista de personal ----------

    [Fact]
    public void El_personal_se_ordena_por_nombres_sin_distinguir_mayusculas_ni_tildes()
    {
        var lista = new[]
        {
            Fila("zoila Ramos"), Fila("Ángel Torres"), Fila("Ana Torres"), Fila("beatriz Luna"),
        };

        var ordenada = OrdenDePersonal.Ordenar(lista).Select(p => p.Nombres);

        Assert.Equal(["Ana Torres", "Ángel Torres", "beatriz Luna", "zoila Ramos"], ordenada);
    }

    [Fact]
    public void Con_los_mismos_nombres_desempata_por_rol_y_el_orden_es_estable()
    {
        var a = Fila("Rosa Quispe", Roles.Director, Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var b = Fila("Rosa Quispe", Roles.MesaDePartes, Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var c = Fila("Rosa Quispe", Roles.Director, Guid.Parse("00000000-0000-0000-0000-000000000001"));

        var ordenada = OrdenDePersonal.Ordenar([a, b, c]);

        Assert.Equal([c, a, b], ordenada);
    }

    [Fact]
    public void Una_lista_vacia_se_ordena_vacia()
        => Assert.Empty(OrdenDePersonal.Ordenar([]));

    // ---------- marca «Usted» (P079, T164) ----------

    [Fact]
    public void Solo_la_fila_activa_de_la_persona_que_consulta_se_marca_como_usted()
    {
        var yo = Guid.CreateVersion7();
        var otra = Guid.CreateVersion7();
        var lista = new[]
        {
            new PersonalVista(yo, "Rosa Mendoza", Roles.AdministradorDeInstitucion, null, null, "activo", true),
            new PersonalVista(otra, "Jorge Palomino", Roles.Director, null, null, "activo"),
        };

        var marcada = MarcaDeUsted.Marcar(lista, yo);

        Assert.True(marcada.Single(p => p.UsuarioId == yo).EsUsted);
        Assert.False(marcada.Single(p => p.UsuarioId == otra).EsUsted);
        Assert.Equal(lista.Select(p => p.Nombres), marcada.Select(p => p.Nombres)); // conserva el orden y los datos
    }

    [Theory]
    [InlineData("invitado")]
    [InlineData("de_baja")]
    public void Una_fila_que_no_esta_activa_nunca_se_marca_como_usted(string estado)
    {
        var yo = Guid.CreateVersion7();

        var marcada = MarcaDeUsted.Marcar([new PersonalVista(yo, "Rosa Mendoza", Roles.Director, null, null, estado)], yo);

        Assert.False(marcada.Single().EsUsted);
    }

    [Fact]
    public void Si_nadie_coincide_ninguna_fila_se_marca()
        => Assert.All(MarcaDeUsted.Marcar([Fila("Ana Torres")], Guid.CreateVersion7()), p => Assert.False(p.EsUsted));

    // ---------- rol efectivo y acceso ----------

    [Theory]
    [InlineData(EstadoDePerfil.Activo, Roles.Director, Roles.Director)]
    [InlineData(EstadoDePerfil.Activo, Roles.AdministradorDeInstitucion, Roles.AdministradorDeInstitucion)]
    [InlineData(EstadoDePerfil.DeBaja, Roles.Director, Roles.Administrado)]
    [InlineData(EstadoDePerfil.Invitado, Roles.MesaDePartes, Roles.Administrado)]
    public void El_rol_efectivo_sale_del_perfil_solo_si_esta_activo(EstadoDePerfil estado, string rol, string esperado)
        => Assert.Equal(esperado, ReglasDeAccesoDelPersonal.RolEfectivo(estado, rol));

    [Fact]
    public void Sin_perfil_el_rol_efectivo_es_administrado()
        => Assert.Equal(Roles.Administrado, ReglasDeAccesoDelPersonal.RolEfectivo(null, null));

    [Theory]
    [InlineData(EstadoDePerfil.DeBaja, false, false)] // personal dado de baja sin casilla: no entra
    [InlineData(EstadoDePerfil.DeBaja, true, true)] // conserva su casilla: entra como administrado
    [InlineData(EstadoDePerfil.Activo, false, true)]
    [InlineData(EstadoDePerfil.Invitado, false, true)]
    [InlineData(null, true, true)]
    [InlineData(null, false, true)] // una cuenta sin perfil de personal no la decide esta regla
    public void La_baja_impide_iniciar_sesion_solo_a_quien_no_conserva_casilla(EstadoDePerfil? estado, bool tieneCasilla, bool esperado)
        => Assert.Equal(esperado, ReglasDeAccesoDelPersonal.PuedeIniciarSesion(estado, tieneCasilla));

    // ---------- activación de una invitación para una cuenta existente ----------

    [Fact]
    public void Con_la_sesion_activa_de_la_misma_cuenta_y_el_correo_verificado_igual_se_permite()
    {
        var cuenta = Guid.CreateVersion7();

        Assert.Null(ReglasDeActivacionDeCuentaExistente.Evaluar(cuenta, cuenta, correoCoincide: true, correoVerificado: true));
    }

    [Fact]
    public void Sin_sesion_activa_responde_no_autenticado()
    {
        var error = ReglasDeActivacionDeCuentaExistente.Evaluar(null, Guid.CreateVersion7(), correoCoincide: true, correoVerificado: true);

        Assert.NotNull(error);
        Assert.Equal("no_autenticado", error.Codigo);
        Assert.Equal(TipoDeError.NoAutenticado, error.Tipo);
    }

    [Fact]
    public void Con_la_sesion_de_otra_cuenta_responde_invitacion_no_corresponde()
    {
        var error = ReglasDeActivacionDeCuentaExistente.Evaluar(Guid.CreateVersion7(), Guid.CreateVersion7(), correoCoincide: true, correoVerificado: true);

        Assert.NotNull(error);
        Assert.Equal("invitacion_no_corresponde", error.Codigo);
        Assert.Equal(TipoDeError.Prohibido, error.Tipo);
    }

    [Theory]
    [InlineData(false, true)] // el correo de la invitación no es el de la cuenta
    [InlineData(true, false)] // el correo de la cuenta no está verificado
    [InlineData(false, false)]
    public void Si_el_correo_no_coincide_o_no_esta_verificado_responde_invitacion_no_corresponde(bool coincide, bool verificado)
    {
        var cuenta = Guid.CreateVersion7();

        var error = ReglasDeActivacionDeCuentaExistente.Evaluar(cuenta, cuenta, coincide, verificado);

        Assert.NotNull(error);
        Assert.Equal("invitacion_no_corresponde", error.Codigo);
    }

    [Fact]
    public void Sin_sesion_prima_sobre_el_correo_distinto()
    {
        var error = ReglasDeActivacionDeCuentaExistente.Evaluar(null, Guid.CreateVersion7(), correoCoincide: false, correoVerificado: false);

        Assert.Equal("no_autenticado", error!.Codigo);
    }

    // ---------- DNI de la búsqueda ----------

    [Theory]
    [InlineData("12345678")]
    [InlineData("00000001")]
    public void Un_dni_de_ocho_digitos_es_valido(string dni)
        => Assert.Null(ReglasDeBusquedaDeAdministrados.ValidarDni(dni));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234567A")]
    [InlineData(" 12345678")]
    [InlineData("12 45678")]
    public void Un_dni_mal_formado_responde_validacion(string? dni)
    {
        var error = ReglasDeBusquedaDeAdministrados.ValidarDni(dni);

        Assert.NotNull(error);
        Assert.Equal("validacion", error.Codigo);
        Assert.Equal(TipoDeError.Validacion, error.Tipo);
    }

    private static PersonalVista Fila(string nombres, string rol = Roles.MesaDePartes, Guid? id = null)
        => new(id ?? Guid.CreateVersion7(), nombres, rol, null, null, "activo");
}
