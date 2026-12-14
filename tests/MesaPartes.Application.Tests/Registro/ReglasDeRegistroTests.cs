using MesaPartes.Domain.Identidad;

namespace MesaPartes.Application.Tests.Registro;

/// <summary>
/// T090 (FR-007, FR-008, FR-012, FR-015, FR-039): reglas del registro de un administrado: formato del DNI, del correo y del celular
/// peruano, longitud de los nombres, exigencia de las tres aceptaciones y vigencia de 1 hora del registro pendiente.
/// </summary>
public class ReglasDeRegistroTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Terminos = Guid.Parse("0197a000-0000-7000-8000-000000000001");
    private static readonly Guid Datos = Guid.Parse("0197a000-0000-7000-8000-000000000002");
    private static readonly Guid Declaracion = Guid.Parse("0197a000-0000-7000-8000-000000000003");

    // ---------- formato de los datos ----------

    [Theory]
    [InlineData("45879123")]
    [InlineData("00000001")]
    public void Un_DNI_de_8_digitos_es_valido(string dni) => Assert.True(ReglasDeRegistro.DniValido(dni));

    [Theory]
    [InlineData("")]
    [InlineData("4587912")]
    [InlineData("458791234")]
    [InlineData("4587912a")]
    [InlineData("4587 123")]
    [InlineData(null)]
    public void Un_DNI_que_no_tiene_8_digitos_no_es_valido(string? dni) => Assert.False(ReglasDeRegistro.DniValido(dni));

    [Theory]
    [InlineData("987654321")]
    [InlineData("900000000")]
    public void Un_celular_peruano_de_9_digitos_que_empieza_con_9_es_valido(string celular) => Assert.True(ReglasDeRegistro.CelularValido(celular));

    [Theory]
    [InlineData("")]
    [InlineData("87654321")]
    [InlineData("887654321")]
    [InlineData("9876543210")]
    [InlineData("98765432a")]
    [InlineData(null)]
    public void Un_celular_que_no_es_peruano_no_es_valido(string? celular) => Assert.False(ReglasDeRegistro.CelularValido(celular));

    // T471 (enmienda 30, R-232): el celular de contacto del administrado es opcional; si se escribe, se valida su formato.

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("987654321")]
    [InlineData(" 987654321 ")]
    public void El_celular_de_contacto_puede_faltar_y_si_se_escribe_es_un_celular_peruano(string? celular)
        => Assert.True(ReglasDeRegistro.CelularDeContactoValido(celular));

    [Theory]
    [InlineData("87654321")]
    [InlineData("887654321")]
    [InlineData("9876543210")]
    [InlineData("98765432a")]
    [InlineData("987 654 321")]
    public void Un_celular_de_contacto_mal_escrito_no_es_valido(string celular)
        => Assert.False(ReglasDeRegistro.CelularDeContactoValido(celular));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" 987654321 ", "987654321")]
    public void El_celular_de_contacto_se_guarda_sin_espacios_y_vacio_es_ninguno(string? celular, string? esperado)
        => Assert.Equal(esperado, ReglasDeRegistro.NormalizarCelularDeContacto(celular));

    [Theory]
    [InlineData("maria.quispe@gmail.com")]
    [InlineData("a@b.pe")]
    public void Un_correo_con_arroba_y_dominio_es_valido(string correo) => Assert.True(ReglasDeRegistro.CorreoValido(correo));

    [Theory]
    [InlineData("")]
    [InlineData("sin-arroba.pe")]
    [InlineData("a@b")]
    [InlineData("a b@c.pe")]
    [InlineData("a@@c.pe")]
    [InlineData(null)]
    public void Un_correo_mal_formado_no_es_valido(string? correo) => Assert.False(ReglasDeRegistro.CorreoValido(correo));

    [Theory]
    [InlineData("Ana", true)]
    [InlineData("María Elena Quispe Huamán", true)]
    [InlineData("  Ana  ", true)]
    [InlineData("An", false)]
    [InlineData("  A ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Los_nombres_tienen_entre_3_y_150_caracteres_sin_contar_los_espacios_de_los_bordes(string? nombres, bool esperado)
        => Assert.Equal(esperado, ReglasDeRegistro.NombresValidos(nombres));

    [Fact]
    public void Unos_nombres_de_mas_de_150_caracteres_no_son_validos() => Assert.False(ReglasDeRegistro.NombresValidos(new string('a', 151)));

    [Fact]
    public void Unos_nombres_de_exactamente_150_caracteres_son_validos() => Assert.True(ReglasDeRegistro.NombresValidos(new string('a', 150)));

    // ---------- aceptaciones (FR-015, FR-039) ----------

    [Fact]
    public void Con_las_tres_aceptaciones_vigentes_no_falta_ninguna()
    {
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(new AceptacionesDeRegistro(Terminos, Datos, Declaracion), new VersionesVigentes(Terminos, Datos, Declaracion));

        Assert.Empty(faltantes);
    }

    [Fact]
    public void Una_aceptacion_ausente_se_nombra()
    {
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(new AceptacionesDeRegistro(Terminos, null, Declaracion), new VersionesVigentes(Terminos, Datos, Declaracion));

        Assert.Equal([TipoDeAceptacion.DatosPersonales], faltantes);
    }

    [Fact]
    public void Una_aceptacion_de_una_version_que_ya_no_es_la_vigente_cuenta_como_faltante()
    {
        var vieja = Guid.Parse("0197a000-0000-7000-8000-0000000000ff");

        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(new AceptacionesDeRegistro(vieja, Datos, Declaracion), new VersionesVigentes(Terminos, Datos, Declaracion));

        Assert.Equal([TipoDeAceptacion.TerminosDeNotificacion], faltantes);
    }

    [Fact]
    public void Sin_ninguna_aceptacion_faltan_las_tres_en_orden()
    {
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(new AceptacionesDeRegistro(null, null, null), new VersionesVigentes(Terminos, Datos, Declaracion));

        Assert.Equal([TipoDeAceptacion.TerminosDeNotificacion, TipoDeAceptacion.DatosPersonales, TipoDeAceptacion.DeclaracionJurada], faltantes);
    }

    [Fact]
    public void La_declaracion_jurada_es_la_que_declara_la_mayoria_de_edad()
    {
        var faltantes = ReglasDeRegistro.AceptacionesFaltantes(new AceptacionesDeRegistro(Terminos, Datos, null), new VersionesVigentes(Terminos, Datos, Declaracion));

        Assert.Equal([TipoDeAceptacion.DeclaracionJurada], faltantes);
    }

    // ---------- registro pendiente (vigencia de 1 hora) ----------

    [Fact]
    public void Un_registro_pendiente_vive_una_hora()
    {
        Assert.Equal(TimeSpan.FromHours(1), RegistroPendiente.Vigencia);
        var registro = RegistroPendiente.Crear(Guid.CreateVersion7(), "dni-idx", "correo-idx", Terminos, Datos, Declaracion, "hash", Ahora);

        Assert.Equal(Ahora + TimeSpan.FromHours(1), registro.ExpiraEn);
        Assert.Equal(Ahora, registro.CreadoEn);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(59, true)]
    [InlineData(60, false)]
    [InlineData(61, false)]
    public void Un_registro_pendiente_deja_de_ser_vigente_a_la_hora(int minutos, bool vigente)
    {
        var registro = RegistroPendiente.Crear(Guid.CreateVersion7(), "dni-idx", "correo-idx", Terminos, Datos, Declaracion, "hash", Ahora);

        Assert.Equal(vigente, registro.EstaVigente(Ahora.AddMinutes(minutos)));
    }

    // ---------- casilla (FR-014) ----------

    [Fact]
    public void Una_casilla_nueva_nace_activa_con_su_fecha_de_activacion()
    {
        var institucion = Guid.CreateVersion7();
        var usuario = Guid.CreateVersion7();

        var casilla = Casilla.Activar(institucion, usuario, Ahora);

        Assert.Equal(Casilla.EstadoActiva, casilla.Estado);
        Assert.Equal(Ahora, casilla.ActivadaEn);
        Assert.Equal(usuario, casilla.UsuarioId);
        Assert.Equal(institucion, casilla.InstitucionId);
    }

    [Fact]
    public void Las_aceptaciones_de_una_cuenta_son_tres_una_por_texto()
    {
        var institucion = Guid.CreateVersion7();
        var usuario = Guid.CreateVersion7();

        var aceptaciones = Aceptacion.DeRegistro(institucion, usuario, new AceptacionesDeRegistro(Terminos, Datos, Declaracion), Ahora);

        Assert.Equal([Terminos, Datos, Declaracion], aceptaciones.Select(a => a.TextoLegalId));
        Assert.All(aceptaciones, a =>
        {
            Assert.Equal(usuario, a.UsuarioId);
            Assert.Equal(institucion, a.InstitucionId);
            Assert.Equal(Ahora, a.AceptadaEn);
        });
    }
}
