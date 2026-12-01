using MesaPartes.Infrastructure.Persistencia;

namespace MesaPartes.Api.IntegrationTests.Persistencia;

/// <summary>
/// T038: el SQL que genera <see cref="AyudaRls"/> para las tablas con institución opcional, para las que dependen de su
/// usuario y para las de un solo rol. No necesita base de datos: comprueba el texto de la política.
/// </summary>
public class AyudaRlsVariantesTests
{
    [Fact]
    public void La_condicion_de_institucion_opcional_separa_el_contexto_de_institucion_del_de_plataforma()
    {
        var condicion = AyudaRls.CondicionInstitucionOpcional();

        Assert.Contains("app.contexto', true) = 'institucion'", condicion, StringComparison.Ordinal);
        Assert.Contains("= nullif(current_setting('app.institucion_id', true), '')::uuid", condicion, StringComparison.Ordinal);
        Assert.Contains("app.contexto', true) = 'plataforma' AND \"institucion_id\" IS NULL", condicion, StringComparison.Ordinal);
    }

    [Fact]
    public void La_politica_de_institucion_opcional_se_fuerza_y_aplica_a_lectura_y_escritura()
    {
        var sql = AyudaRls.HabilitarInstitucionOpcionalSql("usuarios");

        Assert.Contains("ALTER TABLE \"usuarios\" ENABLE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE \"usuarios\" FORCE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains("USING (", sql, StringComparison.Ordinal);
        Assert.Contains("WITH CHECK (", sql, StringComparison.Ordinal);
        Assert.Contains("IS NULL", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void La_politica_por_usuario_exige_que_el_usuario_dueno_sea_visible()
    {
        var sql = AyudaRls.HabilitarPorUsuarioSql("tokens_usuario");

        Assert.Contains("EXISTS (SELECT 1 FROM usuarios u WHERE u.id = \"tokens_usuario\".\"usuario_id\")", sql, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void La_politica_de_un_solo_rol_se_limita_a_ese_rol()
    {
        var sql = AyudaRls.HabilitarSoloParaRolSql("claves_institucion", "mpv_cifrado");

        Assert.Contains("CREATE POLICY aislamiento_por_institucion ON \"claves_institucion\" TO mpv_cifrado", sql, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tabla; DROP TABLE usuarios")]
    [InlineData("Tabla")]
    [InlineData("")]
    public void Los_nombres_de_tabla_no_validos_se_rechazan(string tabla)
    {
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.HabilitarInstitucionOpcionalSql(tabla));
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.HabilitarPorUsuarioSql(tabla));
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.HabilitarSoloParaRolSql(tabla, "mpv_cifrado"));
    }

    [Theory]
    [InlineData("mpv_cifrado; DROP ROLE x")]
    [InlineData("Rol")]
    public void Los_nombres_de_rol_no_validos_se_rechazan(string rol)
    {
        Assert.ThrowsAny<ArgumentException>(() => AyudaRls.HabilitarSoloParaRolSql("claves_institucion", rol));
    }
}
