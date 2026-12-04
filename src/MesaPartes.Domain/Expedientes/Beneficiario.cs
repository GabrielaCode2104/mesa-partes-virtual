using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>Para quién es el trámite (FR-268; data-model.md <c>borradores_presentacion.para_quien</c>).</summary>
public static class ParaQuien
{
    public const string Propio = "propio";
    public const string Representacion = "representacion";

    public static bool EsValido(string? valor) => valor is Propio or Representacion;
}

/// <summary>Situación del beneficiario (FR-268, FR-269): estudiante, con su grado, o exalumno, con su año de egreso.</summary>
public static class SituacionDelBeneficiario
{
    public const string Estudiante = "estudiante";
    public const string Exalumno = "exalumno";
}

/// <summary>Relación del solicitante con el beneficiario (FR-269, FR-270); <c>propio</c> cuando el trámite es para sí mismo.</summary>
public static class RelacionConElBeneficiario
{
    public const string Propio = "propio";
    public const string Padre = "padre";
    public const string Madre = "madre";
    public const string Apoderado = "apoderado";

    /// <summary>Relaciones que se pueden declarar al presentar en representación de un estudiante.</summary>
    public static bool EsDeRepresentacion(string? valor) => valor is Padre or Madre or Apoderado;
}

/// <summary>
/// Beneficiario del trámite (FR-268, FR-269, FR-273; data-model.md <c>beneficiarios.*</c>): el estudiante o exalumno a quien se
/// refiere. Si el trámite es para sí mismo, es el propio solicitante con la relación <c>propio</c>. Sus datos son personales y se
/// cifran al guardarse (eso es de Infrastructure); aquí solo se validan. Los errores dicen qué dato corregir (RNF-16).
/// </summary>
public sealed record Beneficiario(string Nombres, string Dni, string Situacion, string? Grado, int? AnioEgreso, string Relacion)
{
    public const int NombresMinimo = 3;
    public const int NombresMaximo = 150;
    public const int GradoMaximo = 40;
    public const int AnioDeEgresoMinimo = 1950;

    /// <summary>Error de un DNI de beneficiario igual al del solicitante en una representación (FR-269).</summary>
    public static ErrorDeDominio ErrorDniIgualAlSolicitante { get; } = ErrorDeDominio.Validacion(
        "dni_igual_al_solicitante",
        "El documento del estudiante es el mismo que el suyo. Elija la opción «Para mí» si el trámite es para usted.");

    /// <summary>El trámite es para el propio solicitante (estudiante mayor de edad o exalumno), con sus datos ya registrados.</summary>
    public static Resultado<Beneficiario> ParaSiMismo(string nombres, string dni, string? situacion, string? grado, int? anioEgreso, int anioActual)
        => Validar(nombres, dni, situacion, grado, anioEgreso, RelacionConElBeneficiario.Propio, anioActual);

    /// <summary>El trámite es en representación de un estudiante, con la relación declarada (padre, madre o apoderado).</summary>
    public static Resultado<Beneficiario> EnRepresentacion(
        string? nombres, string? dni, string? situacion, string? grado, int? anioEgreso, string? relacion, string dniDelSolicitante, int anioActual)
    {
        if (!RelacionConElBeneficiario.EsDeRepresentacion(relacion))
        {
            return Invalido("Elija su relación con el estudiante. Puede ser padre, madre o apoderado.");
        }

        var validado = Validar(nombres, dni, situacion, grado, anioEgreso, relacion!, anioActual);
        if (validado.EsExito && string.Equals(validado.Valor.Dni, dniDelSolicitante, StringComparison.Ordinal))
        {
            return Resultado.Fallo<Beneficiario>(ErrorDniIgualAlSolicitante);
        }

        return validado;
    }

    private static Resultado<Beneficiario> Validar(
        string? nombres, string? dni, string? situacion, string? grado, int? anioEgreso, string relacion, int anioActual)
    {
        var nombresLimpios = (nombres ?? string.Empty).Trim();
        if (nombresLimpios.Length is < NombresMinimo or > NombresMaximo)
        {
            return Invalido($"Escriba los nombres y apellidos del estudiante, de {NombresMinimo} a {NombresMaximo} caracteres.");
        }

        var dniLimpio = (dni ?? string.Empty).Trim();
        if (dniLimpio.Length != 8 || !dniLimpio.All(char.IsAsciiDigit))
        {
            return Invalido("El DNI del estudiante debe tener 8 números.");
        }

        switch (situacion)
        {
            case SituacionDelBeneficiario.Estudiante:
            {
                var gradoLimpio = (grado ?? string.Empty).Trim();
                if (gradoLimpio.Length is 0 or > GradoMaximo)
                {
                    return Invalido($"Indique el grado que cursa el estudiante, de hasta {GradoMaximo} caracteres.");
                }

                return Resultado.Exito(new Beneficiario(nombresLimpios, dniLimpio, situacion, gradoLimpio, null, relacion));
            }

            case SituacionDelBeneficiario.Exalumno:
                if (anioEgreso is not { } anio || anio < AnioDeEgresoMinimo || anio > anioActual)
                {
                    return Invalido($"Indique el año de egreso, entre {AnioDeEgresoMinimo} y {anioActual}.");
                }

                return Resultado.Exito(new Beneficiario(nombresLimpios, dniLimpio, situacion, null, anio, relacion));

            default:
                return Invalido("Elija la situación del estudiante. Puede ser estudiante o exalumno.");
        }
    }

    private static Resultado<Beneficiario> Invalido(string mensaje)
        => Resultado.Fallo<Beneficiario>(ErrorDeDominio.Validacion("beneficiario_invalido", mensaje));
}
