namespace MesaPartes.Application.Compartido;

/// <summary>
/// Parámetros de seguridad de <c>research.md</c> R-06. Viven en configuración (sección <c>Seguridad</c>): cambiarlos no
/// exige cambiar el código. Los valores por defecto son los aprobados.
/// </summary>
public sealed class SeguridadOptions
{
    // ----- Código de verificación (correo y SMS) -----

    /// <summary>Dígitos del código.</summary>
    public int LongitudDelCodigo { get; set; } = 6;

    /// <summary>Vigencia de un código desde su emisión.</summary>
    public TimeSpan VigenciaDelCodigo { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Intentos fallidos que agotan un código.</summary>
    public int MaximoDeIntentosDelCodigo { get; set; } = 5;

    /// <summary>Espera mínima entre dos envíos al mismo destino.</summary>
    public TimeSpan EsperaEntreEnvios { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Máximo de códigos enviados al mismo destino dentro de <see cref="VentanaDeEnvios"/> (el primer envío cuenta).
    /// </summary>
    public int MaximoDeEnviosPorHora { get; set; } = 5;

    /// <summary>Ventana de conteo de <see cref="MaximoDeEnviosPorHora"/>.</summary>
    public TimeSpan VentanaDeEnvios { get; set; } = TimeSpan.FromHours(1);

    // ----- Sesiones (R-03, T061) -----

    public TimeSpan InactividadDelAdministrado { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan DuracionMaximaDelAdministrado { get; set; } = TimeSpan.FromHours(12);

    public TimeSpan InactividadDelPersonal { get; set; } = TimeSpan.FromMinutes(20);

    public TimeSpan DuracionMaximaDelPersonal { get; set; } = TimeSpan.FromHours(8);

    public TimeSpan InactividadDelSuperadministrador { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan DuracionMaximaDelSuperadministrador { get; set; } = TimeSpan.FromHours(8);

    /// <summary>Vigencia de una sesión que aún espera el segundo factor o su configuración.</summary>
    public TimeSpan DuracionDeSesionPendiente { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Cada cuánto, como máximo, se registra la actividad de una sesión en la base de datos.</summary>
    public TimeSpan IntervaloDeActualizacionDeSesion { get; set; } = TimeSpan.FromMinutes(1);

    // ----- Contraseña, bloqueo y enlaces (los usan T063 y T065) -----

    public int LongitudMinimaDeContrasena { get; set; } = 12;

    public int LongitudMaximaDeContrasena { get; set; } = 128;

    public int IntentosFallidosParaBloquear { get; set; } = 5;

    public TimeSpan DuracionDelBloqueo { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan VigenciaDelEnlaceDeRecuperacion { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan VigenciaDeLaInvitacion { get; set; } = TimeSpan.FromHours(72);
}
