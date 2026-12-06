namespace MesaPartes.Api.Contratos;

/// <summary>Tramo del horario (esquema <c>Horario</c>): día de la semana de 1 (lunes) a 7 (domingo) y horas <c>HH:mm</c>.</summary>
public sealed record TramoDeHorarioContrato(int DiaSemana, string? HoraApertura, string? HoraCierre);

/// <summary>Cuerpo y respuesta de <c>/admin/horario</c> (esquema <c>Horario</c>).</summary>
public sealed record HorarioContrato(IReadOnlyList<TramoDeHorarioContrato>? Tramos);

/// <summary>Cuerpo de <c>POST /admin/dias-inhabiles</c> y de <c>PUT /admin/dias-inhabiles/{diaId}</c> (esquema <c>DiaInhabilEntrada</c>).</summary>
public sealed record DiaInhabilSolicitud(DateOnly? Fecha, string? Motivo);

/// <summary>Respuesta de los días inhábiles (esquema <c>DiaInhabil</c>).</summary>
public sealed record DiaInhabilRespuesta(Guid Id, DateOnly Fecha, string Motivo);

/// <summary>Cuerpo de <c>POST /admin/areas</c> y <c>PUT /admin/areas/{areaId}</c> (esquema <c>AreaEntrada</c>); las reglas las valida el dominio.</summary>
public sealed record AreaSolicitud(string? Nombre, string? Descripcion);

/// <summary>Respuesta de las áreas (esquema <c>Area</c>); <c>PersonasQueAtienden</c> viene de la enmienda 19 del módulo 2 (FR-293).</summary>
public sealed record AreaRespuesta(Guid Id, string Nombre, string? Descripcion, bool Activa, int PersonasQueAtienden);

/// <summary>Cuerpo de <c>POST /admin/personal</c> (esquema <c>InvitarPersonal</c>).</summary>
public sealed record InvitarPersonalSolicitud(string? Nombres, string? Correo, string? Rol, Guid? AreaId);

/// <summary>Cuerpo de <c>PUT /admin/personal/{usuarioId}</c>.</summary>
public sealed record ModificarPersonalSolicitud(string? Rol, Guid? AreaId);

/// <summary>Respuesta del personal (esquema <c>PersonalResumen</c>).</summary>
public sealed record PersonalResumenRespuesta(Guid UsuarioId, string Nombres, string Rol, Guid? AreaId, string? AreaNombre, string Estado, bool SegundoFactorActivo, bool EsUsted);

/// <summary>Cuerpo de <c>POST /admin/administrados/buscar</c> (esquema <c>BuscarAdministrado</c>): el DNI va solo en el cuerpo.</summary>
public sealed record BuscarAdministradoSolicitud(string? Dni);

/// <summary>Respuesta de la búsqueda de un administrado (esquema <c>AdministradoEncontrado</c>).</summary>
public sealed record AdministradoEncontradoRespuesta(Guid UsuarioId, string Nombres, string DniEnmascarado, bool SegundoFactorActivo);

/// <summary>Cuerpo de <c>POST /cuenta/casilla/activar</c>.</summary>
public sealed record ActivarCasillaSolicitud(AceptacionesSolicitud? Aceptaciones);

/// <summary>Evento de la lista de auditoría (esquema <c>EventoAuditoria</c>).</summary>
public sealed record EventoDeAuditoriaRespuesta(
    Guid Id, DateTimeOffset OcurrioEn, string Accion, string? ActorRol, string? EntidadTipo, Guid? EntidadId, string Resultado, string? Motivo,
    string? EntidadNombre, bool EntidadEsUsted);

/// <summary>Página de la lista de auditoría (esquema <c>PaginaAuditoria</c>).</summary>
public sealed record PaginaDeAuditoriaRespuesta(int Pagina, int TotalPaginas, IReadOnlyList<EventoDeAuditoriaRespuesta> Eventos);
