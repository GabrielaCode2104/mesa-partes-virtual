using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Api.Contratos;

/// <summary>Destino de la derivación (esquema <c>VerificarYDerivar.destino</c>); por defecto, el siguiente paso de la ruta.</summary>
public sealed record DestinoSolicitud(Guid? AreaId, Guid? PersonaId);

/// <summary>Cuerpo de <c>POST /gestion/expedientes/{id}/verificar-y-derivar</c> (esquema <c>VerificarYDerivar</c>).</summary>
public sealed record VerificarYDerivarSolicitud(
    int? VersionEsperada, IReadOnlyList<FilaDeVerificacion>? Verificaciones, DestinoSolicitud? Destino, string? Indicacion, string? MotivoDesvio);

/// <summary>Cuerpo de <c>POST /gestion/expedientes/{id}/observar</c> (esquema <c>Observar</c>).</summary>
public sealed record ObservarSolicitud(int? VersionEsperada, string? Motivo, IReadOnlyList<string>? RequisitosObservados);

/// <summary>Cuerpo de <c>tomar</c> y <c>enviar-a-aprobacion</c> (esquema <c>ConVersion</c>).</summary>
public sealed record ConVersionSolicitud(int? VersionEsperada);

/// <summary>Cuerpo de <c>devolver</c> y <c>archivar</c> (esquema <c>ConMotivo</c>).</summary>
public sealed record ConMotivoSolicitud(int? VersionEsperada, string? Motivo);
