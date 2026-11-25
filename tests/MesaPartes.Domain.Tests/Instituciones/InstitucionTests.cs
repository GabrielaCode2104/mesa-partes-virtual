using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Domain.Tests.Instituciones;

/// <summary>T074 (FR-001, FR-003): registro, edición y estados de una institución.</summary>
public class InstitucionTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static Institucion Registrada()
        => Institucion.Registrar(Guid.CreateVersion7(), "Colegio Los Andes", Institucion.TipoPrivada, "los-andes", "#1F3A5F", Ahora).Valor;

    [Fact]
    public void Registrar_deja_la_institucion_activa_con_sus_datos_normalizados()
    {
        var id = Guid.CreateVersion7();

        var resultado = Institucion.Registrar(id, "  Colegio Los Andes ", Institucion.TipoPublica, " Los-Andes ", "#1f3a5f", Ahora);

        Assert.True(resultado.EsExito);
        var institucion = resultado.Valor;
        Assert.Equal(id, institucion.Id);
        Assert.Equal("Colegio Los Andes", institucion.Nombre);
        Assert.Equal(Institucion.TipoPublica, institucion.Tipo);
        Assert.Equal("los-andes", institucion.Subdominio);
        Assert.Equal("#1F3A5F", institucion.ColorInstitucional);
        Assert.Equal(Institucion.EstadoActiva, institucion.Estado);
        Assert.Null(institucion.LogotipoClave);
        Assert.Equal(Ahora, institucion.CreadaEn);
        Assert.Equal(Ahora, institucion.ActualizadaEn);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("ab")]
    public void Registrar_rechaza_un_nombre_de_menos_de_3_caracteres(string? nombre)
    {
        var resultado = Institucion.Registrar(Guid.CreateVersion7(), nombre, Institucion.TipoPublica, "los-andes", "#1F3A5F", Ahora);

        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Fact]
    public void Registrar_acepta_nombres_de_3_y_de_150_caracteres_y_rechaza_151()
    {
        Assert.True(Institucion.Registrar(Guid.CreateVersion7(), new string('a', 3), Institucion.TipoPublica, "los-andes", "#1F3A5F", Ahora).EsExito);
        Assert.True(Institucion.Registrar(Guid.CreateVersion7(), new string('a', 150), Institucion.TipoPublica, "los-andes", "#1F3A5F", Ahora).EsExito);
        Assert.Equal(
            "validacion",
            Institucion.Registrar(Guid.CreateVersion7(), new string('a', 151), Institucion.TipoPublica, "los-andes", "#1F3A5F", Ahora).Error!.Codigo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("mixta")]
    [InlineData("PUBLICA")]
    public void Registrar_rechaza_un_tipo_que_no_es_publica_ni_privada(string? tipo)
    {
        var resultado = Institucion.Registrar(Guid.CreateVersion7(), "Colegio Los Andes", tipo, "los-andes", "#1F3A5F", Ahora);

        Assert.Equal("validacion", resultado.Error!.Codigo);
    }

    [Fact]
    public void Registrar_rechaza_un_subdominio_reservado_y_un_color_con_poco_contraste()
    {
        var reservado = Institucion.Registrar(Guid.CreateVersion7(), "Colegio Los Andes", Institucion.TipoPublica, "www", "#1F3A5F", Ahora);
        var palido = Institucion.Registrar(Guid.CreateVersion7(), "Colegio Los Andes", Institucion.TipoPublica, "los-andes", "#F3EBDD", Ahora);

        Assert.Equal("subdominio_reservado", reservado.Error!.Codigo);
        Assert.Equal("contraste_insuficiente", palido.Error!.Codigo);
    }

    [Fact]
    public void Registrar_rechaza_un_identificador_vacio()
    {
        Assert.Throws<ArgumentException>(
            () => Institucion.Registrar(Guid.Empty, "Colegio Los Andes", Institucion.TipoPublica, "los-andes", "#1F3A5F", Ahora));
    }

    // ---------- edición ----------

    [Fact]
    public void Editar_cambia_solo_lo_informado_y_actualiza_la_fecha()
    {
        var institucion = Registrada();
        var despues = Ahora.AddHours(1);

        var resultado = institucion.Editar("Colegio Nuevo", null, "#5B2A86", despues);

        Assert.True(resultado.EsExito);
        Assert.Equal("Colegio Nuevo", institucion.Nombre);
        Assert.Equal(Institucion.TipoPrivada, institucion.Tipo);
        Assert.Equal("#5B2A86", institucion.ColorInstitucional);
        Assert.Equal("los-andes", institucion.Subdominio);
        Assert.Equal(despues, institucion.ActualizadaEn);
        Assert.Equal(Ahora, institucion.CreadaEn);
    }

    [Fact]
    public void Editar_el_tipo_se_acepta_y_un_tipo_invalido_no_cambia_nada()
    {
        var institucion = Registrada();

        Assert.True(institucion.Editar(null, Institucion.TipoPublica, null, Ahora.AddHours(1)).EsExito);
        Assert.Equal(Institucion.TipoPublica, institucion.Tipo);

        var invalido = institucion.Editar("Otro nombre", "mixta", null, Ahora.AddHours(2));

        Assert.Equal("validacion", invalido.Error!.Codigo);
        Assert.Equal("Colegio Los Andes", institucion.Nombre);
        Assert.Equal(Ahora.AddHours(1), institucion.ActualizadaEn);
    }

    [Fact]
    public void Editar_con_un_color_de_poco_contraste_o_un_nombre_corto_falla_sin_cambiar_nada()
    {
        var institucion = Registrada();

        Assert.Equal("contraste_insuficiente", institucion.Editar(null, null, "#FFFFFF", Ahora.AddHours(1)).Error!.Codigo);
        Assert.Equal("validacion", institucion.Editar("ab", null, null, Ahora.AddHours(1)).Error!.Codigo);
        Assert.Equal("#1F3A5F", institucion.ColorInstitucional);
        Assert.Equal("Colegio Los Andes", institucion.Nombre);
        Assert.Equal(Ahora, institucion.ActualizadaEn);
    }

    [Fact]
    public void Editar_sin_ningun_dato_es_un_error_de_validacion()
    {
        var institucion = Registrada();

        Assert.Equal("validacion", institucion.Editar(null, null, null, Ahora.AddHours(1)).Error!.Codigo);
    }

    // ---------- estados ----------

    [Fact]
    public void Desactivar_y_reactivar_conservan_los_datos()
    {
        var institucion = Registrada();

        Assert.True(institucion.Desactivar(Ahora.AddHours(1)).EsExito);
        Assert.Equal(Institucion.EstadoDesactivada, institucion.Estado);
        Assert.Equal(Ahora.AddHours(1), institucion.ActualizadaEn);

        Assert.True(institucion.Reactivar(Ahora.AddHours(2)).EsExito);
        Assert.Equal(Institucion.EstadoActiva, institucion.Estado);
        Assert.Equal("Colegio Los Andes", institucion.Nombre);
        Assert.Equal("los-andes", institucion.Subdominio);
        Assert.Equal("#1F3A5F", institucion.ColorInstitucional);
    }

    [Fact]
    public void Desactivar_una_institucion_desactivada_es_un_conflicto()
    {
        var institucion = Registrada();
        institucion.Desactivar(Ahora.AddHours(1));

        var resultado = institucion.Desactivar(Ahora.AddHours(2));

        Assert.Equal("institucion_ya_desactivada", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
        Assert.Equal(Ahora.AddHours(1), institucion.ActualizadaEn);
    }

    [Fact]
    public void Reactivar_una_institucion_activa_es_un_conflicto()
    {
        var resultado = Registrada().Reactivar(Ahora.AddHours(1));

        Assert.Equal("institucion_ya_activa", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
    }

    [Fact]
    public void Una_institucion_desactivada_se_puede_editar()
    {
        var institucion = Registrada();
        institucion.Desactivar(Ahora.AddHours(1));

        Assert.True(institucion.Editar("Colegio Renovado", null, null, Ahora.AddHours(2)).EsExito);
        Assert.Equal(Institucion.EstadoDesactivada, institucion.Estado);
    }

    // ---------- logotipo ----------

    [Fact]
    public void Asignar_el_logotipo_guarda_la_clave_y_actualiza_la_fecha()
    {
        var institucion = Registrada();

        institucion.AsignarLogotipo("instituciones/x/logotipo/abc.png", Ahora.AddHours(3));

        Assert.Equal("instituciones/x/logotipo/abc.png", institucion.LogotipoClave);
        Assert.Equal(Ahora.AddHours(3), institucion.ActualizadaEn);
    }

    [Fact]
    public void Asignar_una_clave_vacia_lanza_una_excepcion()
    {
        Assert.Throws<ArgumentException>(() => Registrada().AsignarLogotipo(" ", Ahora));
    }
}
