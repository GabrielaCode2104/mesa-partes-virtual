using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Documentos;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Presentacion;

/// <summary>Datos del solicitante que la presentación necesita (descifrados por Infrastructure).</summary>
public sealed record SolicitanteDePresentacion(Guid Id, string Dni, string Nombres, string Correo);

/// <summary>Expediente ya presentado con una clave de solicitud y su constancia de presentación.</summary>
public sealed record PresentacionExistente(Expediente Expediente, Guid ConstanciaId);

/// <summary>
/// Puerto de persistencia de la presentación (T251). Toda operación es de la institución activa: el filtro global y RLS lo
/// garantizan. Los cambios de borradores y adjuntos se guardan con <see cref="GuardarCambiosAsync"/>; la presentación usa su
/// propia transacción: <see cref="IniciarPresentacionAsync"/>, <see cref="AgregarPresentacion"/> y
/// <see cref="ConfirmarPresentacionAsync"/>.
/// </summary>
public interface IRepositorioDePresentacion
{
    Task<SolicitanteDePresentacion?> SolicitanteAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Estado de la institución leído de la base (sin caché), para no aceptar presentaciones si se desactivó (FR-261).</summary>
    Task<bool> InstitucionActivaAsync(CancellationToken cancelacion);

    Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion);

    /// <summary>Trámite con sus requisitos y su ruta, activo o no; nulo si no existe en la institución.</summary>
    Task<Tramite?> TramiteAsync(Guid id, CancellationToken cancelacion);

    Task<string> NombreDeAreaAsync(Guid areaId, CancellationToken cancelacion);

    Task<BorradorDePresentacion?> BorradorAsync(Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<Adjunto>> AdjuntosDelBorradorAsync(Guid borradorId, CancellationToken cancelacion);

    void Agregar(BorradorDePresentacion borrador);

    void Agregar(Adjunto adjunto);

    void Quitar(Adjunto adjunto);

    void Quitar(BorradorDePresentacion borrador);

    Task GuardarCambiosAsync(CancellationToken cancelacion);

    /// <summary>El expediente que el solicitante ya presentó con esa clave, o nulo.</summary>
    Task<PresentacionExistente?> PresentadoConClaveAsync(Guid solicitanteId, Guid claveSolicitud, CancellationToken cancelacion);

    /// <summary>El expediente que el solicitante presentó desde ese borrador, o nulo (T371, FR-285).</summary>
    Task<Expediente?> PresentadoDesdeBorradorAsync(Guid solicitanteId, Guid borradorId, CancellationToken cancelacion);

    /// <summary>Abre la transacción de la presentación y toma el siguiente número del contador de la institución y el año de Lima.</summary>
    Task<NumeroDeExpediente> IniciarPresentacionAsync(DateTimeOffset ahora, CancellationToken cancelacion);

    /// <summary>Agrega a la transacción el expediente, su primer movimiento, el beneficiario y la constancia.</summary>
    void AgregarPresentacion(ExpedientePresentado presentado, BeneficiarioDeExpediente beneficiario, Constancia constancia);

    /// <summary>
    /// Guarda y confirma la transacción. Devuelve <c>false</c>, después de revertirla entera, si otra solicitud ya presentó con la
    /// misma clave (índice único): el número no se consume y el llamador devuelve el expediente existente.
    /// </summary>
    Task<bool> ConfirmarPresentacionAsync(CancellationToken cancelacion);
}
