using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Pagos;

/// <summary>
/// Persistencia de los pagos en la institución activa (filtro global y RLS). La notificación se procesa en una transacción: el
/// pago se lee con bloqueo de fila y <see cref="ConfirmarConEventoAsync"/> inserta el evento con su clave única
/// <c>(institucion_id, orden_id, x_request_id)</c>; si ya existía, revierte todo lo demás (R-202, capas 1 y 2 de la idempotencia).
/// </summary>
public interface IRepositorioDePagos
{
    Task<Expediente?> ExpedienteDelSolicitanteAsync(Guid expedienteId, Guid solicitanteId, CancellationToken cancelacion);

    Task<bool> InstitucionActivaAsync(CancellationToken cancelacion);

    Task<string> SubdominioAsync(CancellationToken cancelacion);

    Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion);

    /// <summary>Credenciales de la institución con el token y el secreto en claro; nulo si no tiene.</summary>
    Task<CredencialesDePago?> CredencialesAsync(CancellationToken cancelacion);

    /// <summary>Guarda (o reemplaza) las credenciales cifradas.</summary>
    Task GuardarCredencialesAsync(CredencialesDePago credenciales, CancellationToken cancelacion);

    void Agregar(Pago pago);

    Task GuardarCambiosAsync(CancellationToken cancelacion);

    /// <summary>Los intentos de pago del expediente, del más reciente al más antiguo; el primero es el último intento (T370).</summary>
    Task<IReadOnlyList<Pago>> IntentosAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>
    /// El intento pendiente con dirección de pago del expediente, con seguimiento de cambios (T385). La base garantiza que hay a
    /// lo sumo uno (índice único parcial <c>ux_pagos_pendiente_con_orden</c>).
    /// </summary>
    Task<Pago?> PendienteConOrdenAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>
    /// Agrega el intento nuevo y guarda la unidad de trabajo (T385). Devuelve falso, sin guardar nada (tampoco la auditoría), si
    /// otra solicitud ya guardó un intento pendiente con orden para el mismo expediente.
    /// </summary>
    Task<bool> GuardarIntentoNuevoAsync(Pago pago, CancellationToken cancelacion);

    Task<Guid?> ConstanciaDePagoAsync(Guid expedienteId, CancellationToken cancelacion);

    Task<bool> EventoRegistradoAsync(string ordenId, string xRequestId, CancellationToken cancelacion);

    Task IniciarTransaccionAsync(CancellationToken cancelacion);

    /// <summary>El pago con bloqueo de fila (<c>FOR UPDATE</c>) dentro de la transacción.</summary>
    Task<Pago?> PagoParaActualizarAsync(Guid pagoId, CancellationToken cancelacion);

    /// <summary>El expediente con bloqueo de fila dentro de la transacción.</summary>
    Task<Expediente?> ExpedienteParaActualizarAsync(Guid expedienteId, CancellationToken cancelacion);

    /// <summary>Si el expediente ya tiene otro pago aprobado que lo hizo avanzar (sin <c>requiere_reembolso</c>).</summary>
    Task<bool> HayOtroPagoAprobadoAsync(Guid expedienteId, Guid pagoId, CancellationToken cancelacion);

    Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion);

    Task<string?> CorreoDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion);

    void Agregar(Movimiento movimiento);

    void Agregar(Constancia constancia);

    /// <summary>
    /// Inserta el evento (<c>ON CONFLICT DO NOTHING</c>). Si se insertó, guarda los cambios y confirma la transacción; si ya
    /// existía, la revierte sin guardar nada y devuelve falso.
    /// </summary>
    Task<bool> ConfirmarConEventoAsync(EventoDePago evento, CancellationToken cancelacion);
}
