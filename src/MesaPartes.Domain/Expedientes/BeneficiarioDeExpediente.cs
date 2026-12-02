using MesaPartes.Domain.Compartido;

namespace MesaPartes.Domain.Expedientes;

/// <summary>
/// Beneficiario guardado del expediente (FR-269, FR-273; data-model.md <c>beneficiarios.*</c>): una fila por expediente, separada
/// del solicitante. Los nombres y el DNI viajan en claro en <see cref="NombresEnClaro"/> y <see cref="DniEnClaro"/> (no se mapean)
/// y Infrastructure los cifra; el índice ciego del DNI va en <see cref="DniIdx"/>.
/// </summary>
public class BeneficiarioDeExpediente : IPerteneceAInstitucion
{
    public Guid Id { get; set; }

    public Guid InstitucionId { get; set; }

    public Guid ExpedienteId { get; set; }

    /// <summary>Nombres cifrados.</summary>
    public byte[] Nombres { get; set; } = [];

    /// <summary>DNI cifrado.</summary>
    public byte[] Dni { get; set; } = [];

    /// <summary>Índice ciego del DNI (HMAC con la clave de la institución).</summary>
    public string DniIdx { get; set; } = string.Empty;

    /// <summary>Nombres en claro; no se guardan así.</summary>
    public string? NombresEnClaro { get; set; }

    /// <summary>DNI en claro; no se guarda así.</summary>
    public string? DniEnClaro { get; set; }

    public string Situacion { get; set; } = string.Empty;

    public string? Grado { get; set; }

    public int? AnioEgreso { get; set; }

    public string Relacion { get; set; } = string.Empty;

    /// <summary>Registra el beneficiario validado de un expediente (para sí mismo, es el propio solicitante).</summary>
    public static BeneficiarioDeExpediente Registrar(Guid institucionId, Guid expedienteId, Beneficiario beneficiario)
    {
        ArgumentNullException.ThrowIfNull(beneficiario);
        return new BeneficiarioDeExpediente
        {
            Id = Guid.CreateVersion7(),
            InstitucionId = institucionId,
            ExpedienteId = expedienteId,
            NombresEnClaro = beneficiario.Nombres,
            DniEnClaro = beneficiario.Dni,
            Situacion = beneficiario.Situacion,
            Grado = beneficiario.Grado,
            AnioEgreso = beneficiario.AnioEgreso,
            Relacion = beneficiario.Relacion,
        };
    }
}
