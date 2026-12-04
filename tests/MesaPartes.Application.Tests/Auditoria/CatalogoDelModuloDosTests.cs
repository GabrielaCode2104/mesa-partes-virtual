using System.Text.RegularExpressions;
using MesaPartes.Domain.Auditoria;

namespace MesaPartes.Application.Tests.Auditoria;

/// <summary>
/// T210 (RNF-16, FR-252): cada acción de auditoría nueva de <c>data-model.md</c> («Catálogo de acciones de auditoría (nuevas)»)
/// existe en el catálogo cerrado, con el formato <c>entidad.accion</c> y sin datos personales. Fallan hasta que T211 las agregue.
/// </summary>
public sealed partial class CatalogoDelModuloDosTests
{
    private static readonly string[] AccionesDelModuloDos =
    [
        "tramite.creado", "tramite.editado", "tramite.activado", "tramite.desactivado", "tramite.semilla_cargada",
        "tramite.advertencia_dni", "horario.actualizacion_rechazada",
        "expediente.presentado", "expediente.presentacion_rechazada",
        "adjunto.subido", "adjunto.descargado", "adjunto.rechazado",
        "pago.iniciado", "pago.aprobado", "pago.rechazado", "pago.pendiente", "pago.requiere_revision", "pago.tardio_registrado",
        "pago.webhook_rechazado", "pago.webhook_discrepancia", "credenciales_pago.actualizadas",
        "reembolso.solicitado", "reembolso.confirmado", "reembolso.fallido",
        "expediente.verificado", "expediente.derivado", "expediente.desvio", "expediente.tomado", "expediente.devuelto",
        "expediente.enviado_a_aprobacion", "expediente.observado", "expediente.subsanado", "expediente.resuelto", "expediente.notificado", "expediente.archivado",
        "expediente.archivado_automatico", "expediente.transicion_rechazada", "expediente.conflicto_de_estado",
        "expediente.acceso_denegado_propio", "firma.registrada", "firma.alteracion_detectada", "constancia.emitida",
        "notificacion.depositada", "notificacion.leida", "notificacion.aviso_fallido", "plazo.recalculado",
    ];

    [Fact]
    public void La_lista_de_la_prueba_tiene_las_46_acciones_del_modelo_de_datos_sin_repetidas()
    {
        Assert.Equal(46, AccionesDelModuloDos.Length); // 45 de T210 más expediente.enviado_a_aprobacion (enmienda 12)
        Assert.Equal(AccionesDelModuloDos.Length, AccionesDelModuloDos.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Todas_las_acciones_del_modulo_2_existen_en_el_catalogo()
    {
        var faltantes = AccionesDelModuloDos.Where(a => !CatalogoDeAcciones.EsValida(a)).ToList();

        Assert.True(faltantes.Count == 0, $"Acciones del módulo 2 que faltan en el catálogo: {string.Join(", ", faltantes)}");
    }

    [Fact]
    public void Todas_las_acciones_del_catalogo_siguen_el_formato_entidad_punto_accion_y_no_se_repiten()
    {
        Assert.All(CatalogoDeAcciones.Todas, accion => Assert.Matches(FormatoDeAccion(), accion));
        Assert.Equal(CatalogoDeAcciones.Todas.Count, CatalogoDeAcciones.Todas.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Ninguna_accion_del_modulo_2_nombra_datos_personales_ni_secretos()
    {
        string[] prohibidos = ["dni_", "nombre", "correo", "celular", "token", "secreto", "clave", "comentario"];

        // «tramite.advertencia_dni» es la única que menciona el DNI: es una advertencia de la configuración del trámite y no lleva el valor.
        var sospechosas = AccionesDelModuloDos
            .Where(a => a != "tramite.advertencia_dni" && prohibidos.Any(p => a.Contains(p, StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(sospechosas);
    }

    [Fact]
    public void El_catalogo_cerrado_rechaza_variantes_de_mayusculas_o_con_espacios()
    {
        Assert.False(CatalogoDeAcciones.EsValida("Pago.Aprobado"));
        Assert.False(CatalogoDeAcciones.EsValida(" pago.aprobado"));
        Assert.False(CatalogoDeAcciones.EsValida("pago.inventado"));
    }

    [GeneratedRegex("^[a-z]+(_[a-z]+)*\\.[a-z]+(_[a-z]+)*$")]
    private static partial Regex FormatoDeAccion();
}
