using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Presentacion;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>Asunto (solo correo) y texto de un mensaje ya renderizado.</summary>
public sealed record MensajeRenderizado(string Asunto, string Texto);

/// <summary>
/// Plantillas de mensajes en español (T052, R-08, FR-035). Solo llevan los datos indispensables: un código o un enlace y
/// su vigencia, nunca nombres, DNI ni correos. Los enlaces llevan el token en el fragmento de la URL
/// (<c>IConstructorDeEnlaces</c>, T053). Las plantillas de contenido propio de cada historia se agregan con ella.
/// </summary>
public static class PlantillasDeMensajes
{
    public const string CodigoDeVerificacion = "codigo_verificacion";
    public const string Invitacion = "invitacion";
    public const string RestablecerContrasena = "restablecer_contrasena";

    /// <summary>Aviso al titular de un DNI de que alguien intentó crear una casilla con él (FR-049); no lleva datos de nadie.</summary>
    public const string IntentoDeRegistro = "intento_de_registro";

    /// <summary>Aviso de que se cambió la contraseña desde «Mi cuenta» (FR-045); no lleva ni la contraseña ni datos de la persona.</summary>
    public const string ContrasenaCambiada = "contrasena_cambiada";

    /// <summary>Aviso de que se desactivó la verificación en dos pasos desde «Mi cuenta» (T157, FR-021); no lleva datos de la persona.</summary>
    public const string SegundoFactorDesactivado = "segundo_factor_desactivado";

    private static readonly Dictionary<string, string[]> ParametrosObligatorios = new(StringComparer.Ordinal)
    {
        [ContrasenaCambiada] = ["institucion"],
        [SegundoFactorDesactivado] = ["institucion"],
        [IntentoDeRegistro] = ["institucion"],
        [CodigoDeVerificacion] = ["codigo", "minutos"],
        [Invitacion] = ["enlace", "institucion", "horas"],
        [RestablecerContrasena] = ["enlace", "minutos"],
        [PlantillasDeLaPresentacion.ExpedientePresentado] = ["numero", "tramite", "institucion"],
        [Application.Pagos.PlantillasDePagos.PagoAprobado] = ["numero", "tramite", "monto", "institucion"], // T271
        [Application.Gestion.PlantillasDeGestion.ExpedienteObservado] = ["numero"], // T290, sin el motivo; surte_efecto es opcional (T407)
        [Application.Gestion.PlantillasDeGestion.RespuestaNotificada] = ["numero", "surte_efecto"], // T444, sin el resultado ni el motivo
    };

    /// <summary>Cada plantilla con los parámetros que exige; sirve para revisar el texto renderizado de todas (T482).</summary>
    public static IReadOnlyDictionary<string, string[]> ParametrosDeCadaPlantilla => ParametrosObligatorios;

    /// <summary>Indica si la plantilla existe.</summary>
    public static bool Existe(string plantilla) => ParametrosObligatorios.ContainsKey(plantilla);

    /// <summary>Lanza <see cref="ArgumentException"/> si la plantilla no existe o falta un parámetro obligatorio.</summary>
    public static void Validar(string plantilla, IReadOnlyDictionary<string, string> parametros)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        if (!ParametrosObligatorios.TryGetValue(plantilla, out var obligatorios))
        {
            throw new ArgumentException($"La plantilla '{plantilla}' no existe.", nameof(plantilla));
        }

        var faltantes = obligatorios.Where(p => !parametros.TryGetValue(p, out var valor) || string.IsNullOrWhiteSpace(valor)).ToList();
        if (faltantes.Count > 0)
        {
            throw new ArgumentException(
                $"Faltan parámetros de la plantilla '{plantilla}': {string.Join(", ", faltantes)}.", nameof(parametros));
        }
    }

    /// <summary>Cierra una oración con punto sin duplicarlo cuando el texto ya termina en uno, como «8:00 a. m.» (T482).</summary>
    private static string AlFinalDeLaOracion(string? texto)
        => texto is null ? string.Empty : texto.EndsWith('.') ? texto : texto + ".";

    /// <summary>Renderiza la plantilla para un canal.</summary>
    public static MensajeRenderizado Renderizar(string plantilla, CanalDeMensaje canal, IReadOnlyDictionary<string, string> parametros)
    {
        Validar(plantilla, parametros);
        var esSms = canal == CanalDeMensaje.Sms;

        return plantilla switch
        {
            CodigoDeVerificacion => new MensajeRenderizado(
                "Su código de verificación",
                esSms
                    ? $"Mesa de Partes Virtual: su código es {parametros["codigo"]}. Vence en {parametros["minutos"]} minutos. No lo comparta."
                    : $"Su código de verificación es {parametros["codigo"]}. Vence en {parametros["minutos"]} minutos. " +
                      "Si usted no lo solicitó, ignore este mensaje y no comparta el código con nadie."),
            Invitacion => new MensajeRenderizado(
                $"Invitación a {parametros["institucion"]}",
                esSms
                    ? $"Mesa de Partes Virtual: {parametros["institucion"]} le invita a activar su cuenta. Ingrese a este enlace {parametros["enlace"]}"
                    : $"{parametros["institucion"]} le invita a activar su cuenta en Mesa de Partes Virtual. " +
                      $"Tiene las próximas {parametros["horas"]} horas para activarla. Ingrese a este enlace {parametros["enlace"]}"),
            RestablecerContrasena => new MensajeRenderizado(
                "Restablezca su contraseña",
                esSms
                    ? $"Mesa de Partes Virtual: restablezca su contraseña desde este enlace {parametros["enlace"]}"
                    : $"Para restablecer su contraseña, ingrese a este enlace {parametros["enlace"]} dentro de los próximos " +
                      $"{parametros["minutos"]} minutos. Si usted no lo solicitó, ignore este mensaje."),
            ContrasenaCambiada => new MensajeRenderizado(
                "Se cambió su contraseña",
                esSms
                    ? $"Mesa de Partes Virtual: se cambió la contraseña de su cuenta en {parametros["institucion"]}. Si no fue usted, use «¿Olvidó su contraseña?»."
                    : $"La contraseña de su cuenta en {parametros["institucion"]} se cambió y se cerraron sus demás sesiones. " +
                      "Si fue usted, no tiene que hacer nada. Si no fue usted, use «¿Olvidó su contraseña?» en la página de la " +
                      "institución para crear una contraseña nueva y comuníquese con la institución."),
            SegundoFactorDesactivado => new MensajeRenderizado(
                "Se desactivó su verificación en dos pasos",
                esSms
                    ? $"Mesa de Partes Virtual: se desactivó la verificación en dos pasos de su cuenta en {parametros["institucion"]}. Si no fue usted, use «¿Olvidó su contraseña?»."
                    : $"La verificación en dos pasos de su cuenta en {parametros["institucion"]} se desactivó, y se borraron la clave de su " +
                      "aplicación autenticadora y sus códigos de recuperación. Si fue usted, no tiene que hacer nada. Puede volver a " +
                      "activarla cuando quiera desde «Mi cuenta». Si no fue usted, use «¿Olvidó su contraseña?» en la página de la " +
                      "institución para crear una contraseña nueva y comuníquese con la institución."),
            IntentoDeRegistro => new MensajeRenderizado(
                "Alguien intentó crear una casilla con su DNI",
                $"Alguien intentó crear una casilla en {parametros["institucion"]} con su DNI, que ya tiene una casilla. " +
                "No se creó nada y su casilla sigue como estaba. Si fue usted, inicie sesión o use «¿Olvidó su contraseña?» " +
                "en la página de la institución. Si no fue usted, no tiene que hacer nada, porque su contraseña sigue siendo la misma, " +
                "pero puede comunicárselo a la institución."),
            PlantillasDeLaPresentacion.ExpedientePresentado => new MensajeRenderizado(
                $"Expediente {parametros["numero"]} presentado",
                esSms
                    ? $"Mesa de Partes Virtual: {parametros["institucion"]} recibió su trámite {parametros["tramite"]}, expediente {parametros["numero"]}."
                    : $"{parametros["institucion"]} recibió su trámite «{parametros["tramite"]}». Su número de expediente es " +
                      $"{parametros["numero"]}. Puede ver su avance y su constancia de presentación en su casilla."),
            Application.Pagos.PlantillasDePagos.PagoAprobado => new MensajeRenderizado(
                $"Pago recibido del expediente {parametros["numero"]}",
                esSms
                    ? $"Mesa de Partes Virtual: {parametros["institucion"]} recibió su pago de S/ {parametros["monto"]} del expediente {parametros["numero"]}."
                    : $"{parametros["institucion"]} recibió su pago de S/ {parametros["monto"]} por el trámite «{parametros["tramite"]}» " +
                      $"(expediente {parametros["numero"]}). Su expediente pasó a revisión y el plazo empezó a correr. Puede ver " +
                      "la constancia de pago en su casilla."),
            // Enmienda 20 (FR-294): con la notificación en la casilla, dice cuándo surte efecto; nunca lleva el motivo.
            Application.Gestion.PlantillasDeGestion.ExpedienteObservado => new MensajeRenderizado(
                $"Su expediente {parametros["numero"]} tiene una observación",
                (esSms, parametros.TryGetValue("surte_efecto", out var efecto)) switch
                {
                    (true, true) => $"Mesa de Partes Virtual: su expediente {parametros["numero"]} tiene una observación. Revísela en su " +
                                    $"casilla. La notificación surte efecto el {AlFinalDeLaOracion(efecto)}",
                    (true, false) => $"Mesa de Partes Virtual: su expediente {parametros["numero"]} tiene una observación. Revísela en su casilla.",
                    (false, var conEfecto) =>
                        $"Mesa de partes revisó su expediente {parametros["numero"]} y encontró algo por corregir. Ingrese a su casilla " +
                        "para ver la observación y subsanarla dentro del plazo indicado. " +
                        (conEfecto ? $"La notificación surte efecto el {AlFinalDeLaOracion(efecto)} El plazo para subsanar corre desde esa fecha. " : string.Empty) +
                        "Mientras tanto, el plazo de atención de su trámite queda suspendido.",
                }),
            // Enmienda 23 (FR-249, FR-251, FR-305): la respuesta está en la casilla; nunca dice si se aprobó o se denegó.
            Application.Gestion.PlantillasDeGestion.RespuestaNotificada => new MensajeRenderizado(
                $"Respuesta de su expediente {parametros["numero"]}",
                esSms
                    ? $"Mesa de Partes Virtual: la respuesta de su expediente {parametros["numero"]} está en su casilla. La notificación " +
                      $"surte efecto el {AlFinalDeLaOracion(parametros["surte_efecto"])}"
                    : $"La respuesta de su expediente {parametros["numero"]} está en su casilla. La notificación surte efecto el " +
                      $"{AlFinalDeLaOracion(parametros["surte_efecto"])} Desde esa fecha tiene cinco días hábiles para confirmar que la recibió. Basta con " +
                      "abrirla en su casilla."),
            _ => throw new ArgumentException($"La plantilla '{plantilla}' no existe.", nameof(plantilla)),
        };
    }
}
