using System.Text.RegularExpressions;

namespace MesaPartes.Domain.Identidad;

/// <summary>Los tres textos que la persona acepta al registrarse (FR-015).</summary>
public enum TipoDeAceptacion
{
    TerminosDeNotificacion,
    DatosPersonales,
    DeclaracionJurada,
}

/// <summary>Versiones aceptadas de los tres textos; un valor nulo es una aceptación que la persona no dio.</summary>
public sealed record AceptacionesDeRegistro(Guid? TerminosNotificacionId, Guid? DatosPersonalesId, Guid? DeclaracionJuradaId);

/// <summary>Versiones vigentes de los tres textos legales.</summary>
public sealed record VersionesVigentes(Guid TerminosNotificacionId, Guid DatosPersonalesId, Guid DeclaracionJuradaId);

/// <summary>
/// Reglas del registro de un administrado (T093, FR-007, FR-008, FR-012, FR-015, FR-039): formato del DNI, del correo y del
/// celular peruano (desde la enmienda 30, un celular de contacto opcional), longitud de los nombres y exigencia de las tres
/// aceptaciones expresas. No valida el DNI contra ningún servicio
/// oficial (FR-012): solo su formato. La declaración jurada es la que declara la veracidad de los datos y la mayoría de edad.
/// </summary>
public static partial class ReglasDeRegistro
{
    public const int LongitudMinimaDeLosNombres = 3;

    public const int LongitudMaximaDeLosNombres = 150;

    /// <summary>Tiempo mínimo entre dos avisos al mismo titular de un DNI que alguien intentó registrar (FR-049).</summary>
    public static readonly TimeSpan EsperaEntreAvisosAlTitular = TimeSpan.FromHours(1);

    /// <summary>
    /// Indica si corresponde enviar el aviso al titular del DNI: solo si nunca se le avisó o el último aviso fue hace una hora o más,
    /// para que el endpoint no sirva para llenar de correos a una persona (FR-049).
    /// </summary>
    public static bool DebeAvisarAlTitular(DateTimeOffset? ultimoAviso, DateTimeOffset ahora)
        => ultimoAviso is null || ahora - ultimoAviso.Value >= EsperaEntreAvisosAlTitular;

    public static bool DniValido(string? dni) => dni is not null && Dni().IsMatch(dni);

    /// <summary>Celular peruano: 9 dígitos que empiezan con 9.</summary>
    public static bool CelularValido(string? celular) => celular is not null && Celular().IsMatch(celular);

    /// <summary>
    /// Celular de contacto del administrado (enmienda 30, R-232): opcional; si se escribe, sin contar los espacios de los bordes, debe
    /// ser un celular peruano. No se verifica.
    /// </summary>
    public static bool CelularDeContactoValido(string? celular)
        => NormalizarCelularDeContacto(celular) is not { } normalizado || CelularValido(normalizado);

    /// <summary>El celular de contacto sin los espacios de los bordes; vacío o solo espacios es ninguno (<c>null</c>).</summary>
    public static string? NormalizarCelularDeContacto(string? celular)
        => string.IsNullOrWhiteSpace(celular) ? null : celular.Trim();

    public static bool CorreoValido(string? correo) => correo is not null && Correo().IsMatch(correo);

    /// <summary>Entre 3 y 150 caracteres sin contar los espacios de los bordes.</summary>
    public static bool NombresValidos(string? nombres)
        => nombres?.Trim().Length is >= LongitudMinimaDeLosNombres and <= LongitudMaximaDeLosNombres;

    /// <summary>
    /// Aceptaciones que faltan, en el orden de los textos. Una aceptación cuenta solo si apunta a la versión vigente del texto:
    /// aceptar una versión anterior equivale a no haber aceptado el texto vigente.
    /// </summary>
    public static IReadOnlyList<TipoDeAceptacion> AceptacionesFaltantes(AceptacionesDeRegistro aceptadas, VersionesVigentes vigentes)
    {
        ArgumentNullException.ThrowIfNull(aceptadas);
        ArgumentNullException.ThrowIfNull(vigentes);

        var faltantes = new List<TipoDeAceptacion>();
        if (aceptadas.TerminosNotificacionId != vigentes.TerminosNotificacionId)
        {
            faltantes.Add(TipoDeAceptacion.TerminosDeNotificacion);
        }

        if (aceptadas.DatosPersonalesId != vigentes.DatosPersonalesId)
        {
            faltantes.Add(TipoDeAceptacion.DatosPersonales);
        }

        if (aceptadas.DeclaracionJuradaId != vigentes.DeclaracionJuradaId)
        {
            faltantes.Add(TipoDeAceptacion.DeclaracionJurada);
        }

        return faltantes;
    }

    [GeneratedRegex(@"^[0-9]{8}$")]
    private static partial Regex Dni();

    [GeneratedRegex(@"^9[0-9]{8}$")]
    private static partial Regex Celular();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")]
    private static partial Regex Correo();
}
