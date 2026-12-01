using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MesaPartes.Domain.Tramites;

/// <summary>Advertencia de un requisito que menciona el DNI: su posición (desde 1) en la lista y el código estable.</summary>
public sealed record AdvertenciaDeRequisito(int Posicion, string Codigo);

/// <summary>
/// Detecta si el texto de un requisito o el nombre de su documento mencionan el DNI (FR-271, Decreto Legislativo 1246: no se
/// debe exigir copia del DNI). Solo advierte: el trámite se guarda igual. Reconoce «DNI», «D.N.I.» y «documento nacional de
/// identidad» como palabras completas, sin distinguir mayúsculas ni tildes.
/// </summary>
public static partial class DetectorDeMencionDeDni
{
    /// <summary>Código de la advertencia que devuelve el servidor al guardar (<c>advertencias</c>).</summary>
    public const string CodigoDeAdvertencia = "requisito_menciona_dni";

    /// <summary>Indica si el texto menciona el DNI; un texto nulo, vacío o sin mención devuelve falso.</summary>
    public static bool Menciona(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        var normalizado = SinTildes(texto).ToLowerInvariant();
        return SiglaDni().IsMatch(normalizado) || DocumentoNacional().IsMatch(normalizado);
    }

    /// <summary>Advertencias de los requisitos cuyo texto o nombre de documento mencionan el DNI, con su posición desde 1.</summary>
    public static IReadOnlyList<AdvertenciaDeRequisito> Revisar(IReadOnlyList<NuevoRequisito> requisitos)
    {
        ArgumentNullException.ThrowIfNull(requisitos);
        var advertencias = new List<AdvertenciaDeRequisito>();
        for (var i = 0; i < requisitos.Count; i++)
        {
            if (Menciona(requisitos[i].Texto) || Menciona(requisitos[i].NombreDocumento))
            {
                advertencias.Add(new AdvertenciaDeRequisito(i + 1, CodigoDeAdvertencia));
            }
        }

        return advertencias;
    }

    private static string SinTildes(string texto)
    {
        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var resultado = new StringBuilder(descompuesto.Length);
        foreach (var caracter in descompuesto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            resultado.Append(caracter);
        }

        return resultado.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>La sigla como palabra completa, con o sin puntos: dni, d.n.i, d.n.i.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])d\.?n\.?i\.?(?![\p{L}\p{N}])")]
    private static partial Regex SiglaDni();

    [GeneratedRegex(@"documento\s+nacional\s+de\s+identidad")]
    private static partial Regex DocumentoNacional();
}
