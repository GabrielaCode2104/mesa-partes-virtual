using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>
/// Catálogo cerrado de los códigos de error nuevos del módulo 2 (<c>specs/002-.../contracts/openapi.yaml</c>, «Códigos de error
/// estables») con su mensaje en español (RNF-16) y la clase de error que la API traduce al estado HTTP del contrato. Los mensajes
/// dicen qué falló y qué hacer, sin datos personales ni términos técnicos. Los códigos heredados del módulo 1 (<c>validacion</c>,
/// <c>no_encontrado</c>, <c>sin_permiso</c>, <c>institucion_no_disponible</c>, <c>demasiadas_solicitudes</c>) no se repiten aquí.
/// </summary>
public static class ErroresDelModuloDos
{
    /// <summary>
    /// Crear o editar un trámite con un nombre que ya existe en la institución, sin distinguir mayúsculas (P112). Va antes de
    /// <see cref="Lista"/> porque los campos estáticos se inicializan en el orden en que se declaran.
    /// </summary>
    public static ErrorDeDominio TramiteDuplicado { get; } = ErrorDeDominio.Conflicto(
        "tramite_duplicado", "Ya existe un trámite con ese nombre en la institución. Elija otro nombre.");

    private static readonly ErrorDeDominio[] Lista =
    [
        ErrorDeDominio.Conflicto("tramite_no_disponible",
            "El trámite ya no está disponible para presentar. Elija otro trámite de la lista o consulte con la institución."),
        Tramite.ErrorDeHorarioRequerido, // una sola fuente: lo devuelve el dominio al activar un trámite sin horario
        MesaPartes.Application.Administracion.HorarioConTramitesActivos.Error, // lo devuelve el horario del módulo 1 (FR-264)
        ErrorDeDominio.TipoDeContenidoNoSoportado("archivo_no_permitido",
            "El archivo no tiene un formato permitido. Revise los formatos que acepta el requisito y vuelva a intentarlo."),
        ErrorDeDominio.ContenidoDemasiadoGrande("archivo_demasiado_grande",
            "El archivo supera el tamaño máximo permitido. Reduzca su tamaño y vuelva a intentarlo."),
        ErrorDeDominio.ContenidoDemasiadoGrande("limite_de_archivos",
            "Se alcanzó el número máximo de archivos para este requisito. Quite uno antes de agregar otro."),
        ErrorDeDominio.Validacion("requisito_faltante",
            "Falta adjuntar un documento obligatorio. Adjunte todos los documentos que pide el trámite y vuelva a intentarlo."),
        ErrorDeDominio.Validacion("beneficiario_invalido",
            "Los datos del estudiante están incompletos o no son válidos. Revise el número de documento y los nombres."),
        MesaPartes.Domain.Expedientes.Beneficiario.ErrorDniIgualAlSolicitante, // una sola fuente: lo devuelve el dominio (FR-269)
        ErrorDeDominio.Validacion("declaracion_requerida",
            "Debe aceptar la declaración de veracidad para continuar. Marque la casilla de la declaración y vuelva a intentarlo."),
        ErrorDeDominio.Validacion("pagos_no_habilitados",
            "La institución aún no habilitó el pago en línea. Intente de nuevo más tarde o consulte con la institución."),
        ErrorDeDominio.Conflicto("pago_no_pendiente",
            "Este expediente no tiene un pago pendiente. Revise el estado de su expediente en la casilla."),
        ErrorDeDominio.Validacion("credenciales_pago_invalidas",
            "Mercado Pago no reconoció las credenciales ingresadas. Revise los datos y vuelva a intentarlo."),
        ErrorDeDominio.NoAutenticado("firma_invalida",
            "La notificación de pago no se pudo verificar y se descartó. No se cambió ningún dato."),
        ErrorDeDominio.Conflicto("transicion_no_permitida",
            "Esa acción no está permitida para el estado actual del expediente. Actualice la pantalla y revise su estado."),
        ErrorDeDominio.Conflicto("conflicto_de_estado",
            "Otra persona cambió este expediente mientras usted lo revisaba. Actualice la pantalla y vuelva a intentarlo."),
        ErrorDeDominio.Conflicto("area_sin_personal",
            "Nadie atiende esa área en este momento. Elija otra área o pida al administrador que asigne a alguien."),
        ErrorDeDominio.Prohibido("expediente_propio",
            "No puede gestionar un expediente propio ni uno presentado para usted. Pida a otra persona del personal que lo atienda."),
        ErrorDeDominio.Validacion("documento_de_respuesta_requerido",
            "Falta el documento de respuesta. Adjunte el documento antes de continuar."),
        ErrorDeDominio.Conflicto("reembolso_no_permitido",
            "No se puede solicitar este reembolso porque ya se solicitó o ya se realizó. Revise el estado del pago."),
        TramiteDuplicado,
        ErrorDeDominio.ServicioNoDisponible("pasarela_no_disponible", // P120
            "No pudimos comunicarnos con Mercado Pago. No se realizó ningún cobro. Intente de nuevo en unos minutos."),
        ErrorDeDominio.ServicioNoDisponible("pago_no_disponible", // T508 (enmienda 32, FR-321): «Actualizar estado» no pudo consultar
            "No pudimos consultar el estado del pago en Mercado Pago. No se cambió nada. Inténtelo de nuevo en unos minutos."),
        ErrorDeDominio.Conflicto("borrador_ya_enviado", // T371 (enmienda 9, FR-285); la API agrega expedienteId y numero
            "Este trámite ya fue presentado. Revise su seguimiento con el número de expediente."),
        ErrorDeDominio.Conflicto("documento_alterado", // T445 (enmienda 23, FR-304): la huella recalculada no coincide con la firma
            "El documento firmado cambió después de la firma y no se puede notificar. Devuelva el expediente para que se vuelva a firmar."),
    ];

    /// <summary>Los 24 errores del módulo 2.</summary>
    public static IReadOnlyList<ErrorDeDominio> Todos { get; } = Lista;

    /// <summary>Error del catálogo por su código; <see cref="ArgumentException"/> si el código no existe.</summary>
    public static ErrorDeDominio Obtener(string codigo)
        => Lista.FirstOrDefault(e => string.Equals(e.Codigo, codigo, StringComparison.Ordinal))
            ?? throw new ArgumentException($"El código de error «{codigo}» no pertenece al módulo 2.", nameof(codigo));
}
