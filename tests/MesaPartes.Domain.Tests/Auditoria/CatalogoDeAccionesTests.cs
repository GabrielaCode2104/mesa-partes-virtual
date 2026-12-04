using System.Text.RegularExpressions;
using MesaPartes.Domain.Auditoria;

namespace MesaPartes.Domain.Tests.Auditoria;

/// <summary>
/// T048: el catálogo de acciones de auditoría es cerrado y coincide con el de <c>data-model.md</c> (FR-036, R-12). Las
/// pruebas fallan hasta que T049 cree <see cref="CatalogoDeAcciones"/>.
/// </summary>
public sealed partial class CatalogoDeAccionesTests
{
    private static readonly string[] AccionesDelModeloDeDatos =
    [
        "institucion.registrada", "institucion.editada", "institucion.desactivada", "institucion.reactivada",
        "usuario.registrado", "usuario.casilla_activada", "usuario.aceptaciones_registradas",
        "usuario.registro_rechazado_por_dni", "usuario.registro_rechazado_por_correo",
        "sesion.iniciada", "sesion.fallida", "sesion.bloqueo", "sesion.cerrada", "sesion.revocada",
        "contrasena.cambiada", "contrasena.restablecida",
        "segundo_factor.activado", "segundo_factor.desactivado", "segundo_factor.codigo_recuperacion_usado",
        "personal.invitacion_activada", "personal.invitacion_rechazada",
        "segundo_factor.restablecido_por_administrador", "segundo_factor.restablecido_por_superadministrador",
        "administrado.busqueda_para_restablecimiento",
        "personal.alta", "personal.modificado", "personal.baja", "personal.rol_cambiado",
        "area.creada", "area.editada", "area.desactivada",
        "horario.actualizado", "dia_inhabil.creado", "dia_inhabil.editado", "dia_inhabil.eliminado",
    ];

    // Eventos diferidos por la enmienda 3: no deben existir en esta entrega.
    private static readonly string[] AccionesDiferidas =
    [
        "institucion.subdominio_corregido", "institucion.identidad_visual_cambiada", "contacto.correo_cambiado",
        "contacto.celular_cambiado", "segundo_factor.recuperacion_iniciada", "segundo_factor.restablecido_por_par",
        "superadministrador.alta", "superadministrador.baja", "usuario.identidad_corregida",
    ];

    [Fact]
    public void El_catalogo_contiene_las_acciones_del_modulo_1_y_las_46_del_modulo_2_y_ninguna_otra()
    {
        // T211: las 35 del módulo 1 no cambian; las 46 del módulo 2 (45 de T210 más expediente.enviado_a_aprobacion de la
        // enmienda 12) se comprueban una por una en CatalogoDelModuloDosTests.
        Assert.All(AccionesDelModeloDeDatos, accion => Assert.True(CatalogoDeAcciones.EsValida(accion), $"Falta {accion}."));
        Assert.Equal(AccionesDelModeloDeDatos.Length + 46, CatalogoDeAcciones.Todas.Count);
    }

    [Fact]
    public void Las_acciones_no_se_repiten()
    {
        Assert.Equal(CatalogoDeAcciones.Todas.Count, CatalogoDeAcciones.Todas.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Cada_accion_tiene_el_formato_entidad_punto_evento_en_minusculas_sin_datos_personales()
    {
        foreach (var accion in CatalogoDeAcciones.Todas)
        {
            Assert.Matches(FormatoDeAccion(), accion);
        }
    }

    [Theory]
    [InlineData("institucion.registrada")]
    [InlineData("sesion.fallida")]
    [InlineData("dia_inhabil.eliminado")]
    public void Una_accion_del_catalogo_es_valida(string accion)
    {
        Assert.True(CatalogoDeAcciones.EsValida(accion));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("INSTITUCION.REGISTRADA")]
    [InlineData("institucion.borrada")]
    [InlineData("usuario.registrado; DROP TABLE auditoria")]
    public void Una_accion_fuera_del_catalogo_no_es_valida(string? accion)
    {
        Assert.False(CatalogoDeAcciones.EsValida(accion));
    }

    [Fact]
    public void Los_eventos_diferidos_por_la_enmienda_3_no_estan_en_el_catalogo()
    {
        foreach (var accion in AccionesDiferidas)
        {
            Assert.False(CatalogoDeAcciones.EsValida(accion), $"{accion} está diferida y no debe estar en el catálogo.");
        }
    }

    [Fact]
    public void Los_resultados_permitidos_son_exito_y_fallo()
    {
        Assert.Equal(["exito", "fallo"], ResultadoDeAuditoria.Todos.Order(StringComparer.Ordinal));
        Assert.True(ResultadoDeAuditoria.EsValido("exito"));
        Assert.False(ResultadoDeAuditoria.EsValido("quizas"));
    }

    [GeneratedRegex("^[a-z_]+\\.[a-z_]+$")]
    private static partial Regex FormatoDeAccion();
}
