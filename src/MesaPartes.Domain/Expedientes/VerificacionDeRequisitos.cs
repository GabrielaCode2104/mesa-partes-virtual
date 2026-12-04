using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>Claves especiales de la lista de verificación (FR-266).</summary>
public static class ClaveDeVerificacion
{
    /// <summary>Fila «Relación con el estudiante verificada con los registros de la institución», solo en representaciones.</summary>
    public const string RelacionEstudiante = "relacion_estudiante";
}

/// <summary>Una fila de la lista de verificación: la clave del requisito y si está conforme.</summary>
public sealed record FilaDeVerificacion(string Clave, bool Conforme);

/// <summary>
/// Lista de verificación de mesa de partes (FR-266): una fila por requisito que corresponda según la relación, más la relación
/// con el estudiante en una representación. Esqueleto de T279: se implementa en T286.
/// </summary>
public sealed class VerificacionDeRequisitos
{
    private VerificacionDeRequisitos()
    {
    }

    /// <summary>Filas en el orden del trámite congelado, con la relación al final.</summary>
    public IReadOnlyList<FilaDeVerificacion> Filas => throw new NotImplementedException("T286");

    public bool TodasConformes => throw new NotImplementedException("T286");

    /// <summary>Claves de las filas no conformes, en el orden de la lista.</summary>
    public IReadOnlyList<string> NoConformes => throw new NotImplementedException("T286");

    /// <summary>Claves que debe tener la lista para el trámite congelado y la relación declarada.</summary>
    public static IReadOnlyList<string> ClavesQueCorresponden(TramiteCongelado tramite, string relacion)
        => throw new NotImplementedException("T286");

    /// <summary>
    /// Arma la lista: <c>requisito_faltante</c> si falta marcar alguna fila (con las claves en la extensión <c>faltantes</c>) y
    /// <c>validacion</c> si hay una clave ajena o repetida.
    /// </summary>
    public static Resultado<VerificacionDeRequisitos> Crear(TramiteCongelado tramite, string relacion, IReadOnlyList<FilaDeVerificacion> filas)
        => throw new NotImplementedException("T286");
}

/// <summary>Resultado guardado de un requisito en una verificación (data-model.md <c>verificaciones_requisito.*</c>).</summary>
public sealed class VerificacionDeRequisito : IPerteneceAInstitucion
{
    public Guid Id { get; init; }

    public Guid InstitucionId { get; init; }

    public Guid MovimientoId { get; init; }

    public string RequisitoClave { get; init; } = string.Empty;

    public bool Conforme { get; init; }
}
