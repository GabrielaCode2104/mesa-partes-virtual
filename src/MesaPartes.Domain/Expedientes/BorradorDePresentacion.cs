using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Presentación en preparación (pasos 2 y 3 de la interfaz; R-204, R-205; data-model.md <c>borradores_presentacion.*</c>): el
/// trámite elegido, el solicitante, para quién es, la situación y la relación. Si es en representación, los nombres y el DNI del
/// estudiante viajan en claro en <see cref="BeneficiarioNombresEnClaro"/> y <see cref="BeneficiarioDniEnClaro"/> (no se mapean) y
/// Infrastructure los cifra en <see cref="BeneficiarioNombres"/> y <see cref="BeneficiarioDni"/>, con el índice ciego del DNI en
/// <see cref="BeneficiarioDniIdx"/>. Vence a las 24 horas; se elimina al presentarse.
/// </summary>
public class BorradorDePresentacion : IPerteneceAInstitucion
{
    /// <summary>Vigencia de un borrador.</summary>
    public static readonly TimeSpan Vigencia = TimeSpan.FromHours(24);

    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid TramiteId { get; set; }

    public Guid SolicitanteId { get; set; }

    public string ParaQuien { get; set; } = string.Empty;

    public string Situacion { get; set; } = string.Empty;

    public string? Grado { get; set; }

    public int? AnioEgreso { get; set; }

    public string Relacion { get; set; } = string.Empty;

    /// <summary>Nombres del estudiante cifrados (solo en una representación).</summary>
    public byte[]? BeneficiarioNombres { get; set; }

    /// <summary>DNI del estudiante cifrado (solo en una representación).</summary>
    public byte[]? BeneficiarioDni { get; set; }

    /// <summary>Índice ciego del DNI del estudiante (HMAC con la clave de la institución), para compararlo sin descifrar.</summary>
    public string? BeneficiarioDniIdx { get; set; }

    /// <summary>Nombres del estudiante en claro; no se guardan así.</summary>
    public string? BeneficiarioNombresEnClaro { get; set; }

    /// <summary>DNI del estudiante en claro; no se guarda así.</summary>
    public string? BeneficiarioDniEnClaro { get; set; }

    public DateTimeOffset CreadoEn { get; set; }

    public DateTimeOffset ExpiraEn { get; set; }

    /// <summary>
    /// Crea el borrador con el beneficiario ya validado. Si es para sí mismo, no guarda datos de otra persona: los del solicitante
    /// ya están en su cuenta.
    /// </summary>
    public static BorradorDePresentacion Crear(Guid institucionId, Guid tramiteId, Guid solicitanteId, Beneficiario beneficiario, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(beneficiario);
        var esPropio = beneficiario.Relacion == RelacionConElBeneficiario.Propio;
        return new BorradorDePresentacion
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            TramiteId = tramiteId,
            SolicitanteId = solicitanteId,
            ParaQuien = esPropio ? Expedientes.ParaQuien.Propio : Expedientes.ParaQuien.Representacion,
            Situacion = beneficiario.Situacion,
            Grado = beneficiario.Grado,
            AnioEgreso = beneficiario.AnioEgreso,
            Relacion = beneficiario.Relacion,
            BeneficiarioNombresEnClaro = esPropio ? null : beneficiario.Nombres,
            BeneficiarioDniEnClaro = esPropio ? null : beneficiario.Dni,
            CreadoEn = ahora,
            ExpiraEn = ahora + Vigencia,
        };
    }

    /// <summary>Un borrador vence al cumplir 24 horas.</summary>
    public bool EstaVencido(DateTimeOffset ahora) => ahora >= ExpiraEn;
}
