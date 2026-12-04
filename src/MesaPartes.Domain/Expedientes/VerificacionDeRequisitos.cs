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
/// con el estudiante en una representación. La clave de un requisito es su identificador dentro del trámite congelado.
/// </summary>
public sealed class VerificacionDeRequisitos
{
    private VerificacionDeRequisitos(IReadOnlyList<FilaDeVerificacion> filas)
    {
        Filas = filas;
        NoConformes = [.. filas.Where(f => !f.Conforme).Select(f => f.Clave)];
    }

    /// <summary>Filas en el orden del trámite congelado, con la relación al final.</summary>
    public IReadOnlyList<FilaDeVerificacion> Filas { get; }

    public bool TodasConformes => NoConformes.Count == 0;

    /// <summary>Claves de las filas no conformes, en el orden de la lista.</summary>
    public IReadOnlyList<string> NoConformes { get; }

    /// <summary>Claves que debe tener la lista para el trámite congelado y la relación declarada.</summary>
    public static IReadOnlyList<string> ClavesQueCorresponden(TramiteCongelado tramite, string relacion)
    {
        ArgumentNullException.ThrowIfNull(tramite);

        var claves = tramite.RequisitosExigibles(relacion).Select(r => r.Id.ToString()).ToList();
        if (relacion != RelacionConElBeneficiario.Propio)
        {
            claves.Add(ClaveDeVerificacion.RelacionEstudiante);
        }

        return claves;
    }

    /// <summary>
    /// Arma la lista: <c>requisito_faltante</c> si falta marcar alguna fila (con las claves en la extensión <c>faltantes</c>) y
    /// <c>validacion</c> si hay una clave ajena o repetida.
    /// </summary>
    public static Resultado<VerificacionDeRequisitos> Crear(TramiteCongelado tramite, string relacion, IReadOnlyList<FilaDeVerificacion> filas)
    {
        ArgumentNullException.ThrowIfNull(tramite);
        ArgumentNullException.ThrowIfNull(filas);

        var claves = ClavesQueCorresponden(tramite, relacion);
        if (filas.Any(f => !claves.Contains(f.Clave)))
        {
            return Resultado.Fallo<VerificacionDeRequisitos>(ErrorDeDominio.Validacion(
                "validacion", "La lista de verificación tiene un requisito que no corresponde a este expediente. Recargue el expediente."));
        }

        if (filas.Select(f => f.Clave).Distinct(StringComparer.Ordinal).Count() != filas.Count)
        {
            return Resultado.Fallo<VerificacionDeRequisitos>(ErrorDeDominio.Validacion(
                "validacion", "La lista de verificación tiene un requisito repetido. Marque cada requisito una sola vez."));
        }

        var faltantes = claves.Where(c => filas.All(f => f.Clave != c)).ToArray();
        if (faltantes.Length > 0)
        {
            var nombres = faltantes.Select(c => $"«{NombreDeLaFila(tramite, c)}»").ToList();
            var lista = nombres.Count == 1 ? nombres[0] : $"{string.Join(", ", nombres[..^1])} y {nombres[^1]}";
            return Resultado.Fallo<VerificacionDeRequisitos>(ErrorDeDominio
                .Validacion("requisito_faltante", $"Falta marcar {lista} como conforme o no conforme.")
                .ConExtensiones(new Dictionary<string, object> { ["faltantes"] = faltantes }));
        }

        return Resultado.Exito(new VerificacionDeRequisitos([.. claves.Select(c => filas.First(f => f.Clave == c))]));
    }

    private static string NombreDeLaFila(TramiteCongelado tramite, string clave)
        => clave == ClaveDeVerificacion.RelacionEstudiante
            ? "Relación con el estudiante verificada con los registros de la institución"
            : tramite.Requisitos.First(r => r.Id.ToString() == clave).Texto;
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
