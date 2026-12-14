using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Api.Contratos;

/// <summary>Destino de la derivación (esquema <c>VerificarYDerivar.destino</c>); por defecto, el siguiente paso de la ruta.</summary>
public sealed record DestinoSolicitud(Guid? AreaId, Guid? PersonaId);

/// <summary>Cuerpo de <c>POST /gestion/expedientes/{id}/verificar-y-derivar</c> (esquema <c>VerificarYDerivar</c>).</summary>
public sealed record VerificarYDerivarSolicitud(
    int? VersionEsperada, IReadOnlyList<FilaDeVerificacion>? Verificaciones, DestinoSolicitud? Destino, string? Indicacion, string? MotivoDesvio);

/// <summary>
/// Cuerpo de <c>POST /gestion/expedientes/{id}/dar-visto-bueno-y-derivar</c> (enmienda 32, FR-313): el motivo del desvío se llama
/// <c>motivo</c> en el contrato (T499).
/// </summary>
public sealed record VistoBuenoYDerivarSolicitud(int? VersionEsperada, Guid? AreaDestinoId, string? Motivo);

/// <summary>Cuerpo de <c>POST /gestion/expedientes/{id}/observar</c> (esquema <c>Observar</c>).</summary>
public sealed record ObservarSolicitud(int? VersionEsperada, string? Motivo, IReadOnlyList<string>? RequisitosObservados);

/// <summary>Cuerpo de <c>tomar</c> y <c>enviar-a-aprobacion</c> (esquema <c>ConVersion</c>).</summary>
public sealed record ConVersionSolicitud(int? VersionEsperada);

/// <summary>Cuerpo de <c>archivar</c> (esquema <c>ConMotivo</c>).</summary>
public sealed record ConMotivoSolicitud(int? VersionEsperada, string? Motivo);

/// <summary>Cuerpo de <c>devolver</c> (esquema <c>Devolucion</c>, FR-312): <c>tipo</c> es <c>correccion</c> o <c>complemento</c>.</summary>
public sealed record DevolucionSolicitud(int? VersionEsperada, string? Motivo, string? Tipo = null);

/// <summary>
/// Cuerpo de <c>POST /gestion/expedientes/{id}/resolver</c> (esquema <c>Resolver</c>, T304): la decisión del director y el motivo,
/// obligatorio al denegar. El caso de uso valida la decisión y el motivo; con aprobar, un motivo se rechaza y no se descarta.
/// </summary>
public sealed record ResolverSolicitud(int? VersionEsperada, string? Resultado, string? Motivo);
