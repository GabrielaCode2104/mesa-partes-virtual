using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Presentacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Application.Gestion;

/// <summary>Casos de uso de la gestión de expedientes (FR-229 a FR-240). Esqueleto de T280: se implementa en T287.</summary>
public sealed class ServicioDeGestion : IGestion
{
    public ServicioDeGestion(
        IRepositorioDeGestion repositorio,
        IAlmacenDeDocumentos almacen,
        ICalendarioInstitucional calendario,
        IBandejaDeSalida bandeja,
        IRegistroDeAuditoria auditoria,
        IContextoDeInstitucion contexto,
        IReloj reloj)
    {
        // Esqueleto: las dependencias se usan en T287.
        _ = (repositorio, almacen, calendario, bandeja, auditoria, contexto, reloj);
    }

    public Task<Resultado<BandejaVista>> BandejaAsync(Guid usuarioId, string rol, string? vista, int pagina, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> ObtenerAsync(Guid usuarioId, string rol, Guid expedienteId, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> VerificarYDerivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaVerificarYDerivar entrada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> ObservarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaObservar entrada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> TomarAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> DevolverAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<AdjuntoVista>> AdjuntarRespuestaAsync(
        Guid usuarioId, string rol, Guid expedienteId, string? nombreOriginal, ReadOnlyMemory<byte> contenido, int? versionEsperada,
        CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> EnviarAAprobacionAsync(
        Guid usuarioId, string rol, Guid expedienteId, int versionEsperada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");

    public Task<Resultado<ExpedienteDeGestionVista>> ArchivarAsync(
        Guid usuarioId, string rol, Guid expedienteId, EntradaConMotivo entrada, CancellationToken cancelacion)
        => throw new NotImplementedException("T287");
}
