namespace MesaPartes.Api.Contratos;

/// <summary>Tramo del horario (esquema <c>Horario</c>): día de la semana de 1 (lunes) a 7 (domingo) y horas <c>HH:mm</c>.</summary>
public sealed record TramoDeHorarioContrato(int DiaSemana, string? HoraApertura, string? HoraCierre);

/// <summary>Cuerpo y respuesta de <c>/admin/horario</c> (esquema <c>Horario</c>).</summary>
public sealed record HorarioContrato(IReadOnlyList<TramoDeHorarioContrato>? Tramos);

/// <summary>Cuerpo de <c>POST /admin/dias-inhabiles</c> y de <c>PUT /admin/dias-inhabiles/{diaId}</c> (esquema <c>DiaInhabilEntrada</c>).</summary>
public sealed record DiaInhabilSolicitud(DateOnly? Fecha, string? Motivo);

/// <summary>Respuesta de los días inhábiles (esquema <c>DiaInhabil</c>).</summary>
public sealed record DiaInhabilRespuesta(Guid Id, DateOnly Fecha, string Motivo);

/// <summary>Evento de la lista de auditoría (esquema <c>EventoAuditoria</c>).</summary>
public sealed record EventoDeAuditoriaRespuesta(
    Guid Id, DateTimeOffset OcurrioEn, string Accion, string? ActorRol, string? EntidadTipo, Guid? EntidadId, string Resultado, string? Motivo);

/// <summary>Página de la lista de auditoría (esquema <c>PaginaAuditoria</c>).</summary>
public sealed record PaginaDeAuditoriaRespuesta(int Pagina, int TotalPaginas, IReadOnlyList<EventoDeAuditoriaRespuesta> Eventos);
