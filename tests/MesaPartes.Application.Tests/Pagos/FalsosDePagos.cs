using MesaPartes.Application.Pagos;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;

namespace MesaPartes.Application.Tests.Pagos;

/// <summary>Repositorio de pagos en memoria: emula la clave única de <c>eventos_pago</c> y la transacción de la notificación.</summary>
internal sealed class RepositorioDePagosFalso : IRepositorioDePagos
{
    private readonly List<Pago> _pendientesDeGuardar = [];
    private readonly List<Movimiento> _movimientosSinConfirmar = [];
    private readonly List<Constancia> _constanciasSinConfirmar = [];

    public Dictionary<Guid, (Expediente Expediente, string Correo)> Expedientes { get; } = [];

    public List<Pago> Pagos { get; } = [];

    public List<EventoDePago> Eventos { get; } = [];

    public List<Movimiento> Movimientos { get; } = [];

    public List<Constancia> Constancias { get; } = [];

    public CredencialesDePago? Credenciales { get; set; }

    public bool InstitucionActiva { get; set; } = true;

    public int Guardados { get; private set; }

    /// <summary>T263: cuenta los eventos de auditoría registrados; se anota en cada guardado para saber si la auditoría entró.</summary>
    public Func<int>? EventosDeAuditoria { get; set; }

    /// <summary>Eventos de auditoría ya registrados en el momento de cada guardado.</summary>
    public List<int> AuditoriaAlGuardar { get; } = [];

    public int TransaccionesRevertidas { get; private set; }

    public void Agregar(Expediente expediente, string correo = "rosa@ejemplo.pe") => Expedientes[expediente.Id] = (expediente, correo);

    public Task<Expediente?> ExpedienteDelSolicitanteAsync(Guid expedienteId, Guid solicitanteId, CancellationToken cancelacion)
        => Task.FromResult(Expedientes.TryGetValue(expedienteId, out var e) && e.Expediente.SolicitanteId == solicitanteId ? e.Expediente : null);

    public Task<bool> InstitucionActivaAsync(CancellationToken cancelacion) => Task.FromResult(InstitucionActiva);

    public Task<string> SubdominioAsync(CancellationToken cancelacion) => Task.FromResult("colegio");

    public Task<string> NombreDeInstitucionAsync(CancellationToken cancelacion) => Task.FromResult("Colegio de Prueba");

    public Task<CredencialesDePago?> CredencialesAsync(CancellationToken cancelacion) => Task.FromResult(Credenciales);

    public Task GuardarCredencialesAsync(CredencialesDePago credenciales, CancellationToken cancelacion)
    {
        Credenciales = credenciales;
        Guardados++;
        AuditoriaAlGuardar.Add(EventosDeAuditoria?.Invoke() ?? 0);
        return Task.CompletedTask;
    }

    public void Agregar(Pago pago) => _pendientesDeGuardar.Add(pago);

    public Task GuardarCambiosAsync(CancellationToken cancelacion)
    {
        Pagos.AddRange(_pendientesDeGuardar);
        _pendientesDeGuardar.Clear();
        Guardados++;
        AuditoriaAlGuardar.Add(EventosDeAuditoria?.Invoke() ?? 0);
        return Task.CompletedTask;
    }

    /// <summary>Intento que «otra solicitud» guarda justo antes que el de la prueba, para simular que esta pierde la carrera.</summary>
    public Pago? GanadorDeLaCarrera { get; set; }

    /// <summary>Intentos nuevos rechazados por el índice emulado <c>ux_pagos_pendiente_con_orden</c>.</summary>
    public int ChoquesConElIndice { get; private set; }

    /// <summary>Emula el índice único parcial: un solo pendiente con dirección de pago por expediente (T385).</summary>
    public Task<bool> GuardarIntentoNuevoAsync(Pago pago, CancellationToken cancelacion)
    {
        if (GanadorDeLaCarrera is { } ganador)
        {
            Pagos.Add(ganador);
            GanadorDeLaCarrera = null;
        }

        if (pago.UrlDePago is not null
            && Pagos.Any(p => p.ExpedienteId == pago.ExpedienteId && p.Estado == EstadoDePago.Pendiente && p.UrlDePago is not null))
        {
            ChoquesConElIndice++;
            return Task.FromResult(false);
        }

        Pagos.Add(pago);
        Guardados++;
        AuditoriaAlGuardar.Add(EventosDeAuditoria?.Invoke() ?? 0);
        return Task.FromResult(true);
    }

    public Task<Pago?> PendienteConOrdenAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Pagos.SingleOrDefault(p => p.ExpedienteId == expedienteId && p.Estado == EstadoDePago.Pendiente && p.UrlDePago is not null));

    public Task<IReadOnlyList<Pago>> IntentosAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult<IReadOnlyList<Pago>>([.. Pagos.Where(p => p.ExpedienteId == expedienteId).OrderByDescending(p => p.CreadoEn).ThenByDescending(p => p.Id)]);

    public Task<Guid?> ConstanciaDePagoAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Constancias.FirstOrDefault(c => c.ExpedienteId == expedienteId && c.Tipo == TipoDeConstancia.Pago)?.Id);

    public Task<bool> EventoRegistradoAsync(string ordenId, string xRequestId, CancellationToken cancelacion)
        => Task.FromResult(Eventos.Any(e => e.OrdenId == ordenId && e.XRequestId == xRequestId));

    public Task IniciarTransaccionAsync(CancellationToken cancelacion) => Task.CompletedTask;

    public Task<Pago?> PagoParaActualizarAsync(Guid pagoId, CancellationToken cancelacion)
        => Task.FromResult(Pagos.FirstOrDefault(p => p.Id == pagoId));

    public Task<Expediente?> ExpedienteParaActualizarAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(Expedientes.TryGetValue(expedienteId, out var e) ? e.Expediente : null);

    public Task<bool> HayOtroPagoAprobadoAsync(Guid expedienteId, Guid pagoId, CancellationToken cancelacion)
        => Task.FromResult(Pagos.Any(p => p.ExpedienteId == expedienteId && p.Id != pagoId && p.Estado == EstadoDePago.Aprobado && !p.RequiereReembolso));

    public Task<int> SiguienteSecuenciaAsync(Guid expedienteId, CancellationToken cancelacion)
        => Task.FromResult(1 + Movimientos.Count(m => m.ExpedienteId == expedienteId) + 1);

    public Task<string?> CorreoDelSolicitanteAsync(Guid solicitanteId, CancellationToken cancelacion)
        => Task.FromResult<string?>(Expedientes.Values.FirstOrDefault(e => e.Expediente.SolicitanteId == solicitanteId).Correo);

    public void Agregar(Movimiento movimiento) => _movimientosSinConfirmar.Add(movimiento);

    public void Agregar(Constancia constancia) => _constanciasSinConfirmar.Add(constancia);

    public Task<bool> ConfirmarConEventoAsync(EventoDePago evento, CancellationToken cancelacion)
    {
        if (Eventos.Any(e => e.OrdenId == evento.OrdenId && e.XRequestId == evento.XRequestId))
        {
            _movimientosSinConfirmar.Clear();
            _constanciasSinConfirmar.Clear();
            TransaccionesRevertidas++;
            return Task.FromResult(false);
        }

        Eventos.Add(evento);
        Movimientos.AddRange(_movimientosSinConfirmar);
        Constancias.AddRange(_constanciasSinConfirmar);
        _movimientosSinConfirmar.Clear();
        _constanciasSinConfirmar.Clear();
        return Task.FromResult(true);
    }
}

/// <summary>Pasarela en memoria: guarda las órdenes creadas y devuelve la orden que la prueba prepara.</summary>
internal sealed class PasarelaFalsa : IPasarelaDePagos
{
    public bool EsSimulada { get; set; }

    public List<(string Token, SolicitudDeOrden Solicitud)> OrdenesCreadas { get; } = [];

    public Dictionary<string, OrdenConsultada> Ordenes { get; } = [];

    public List<string> TokensDeConsulta { get; } = [];

    public bool Caida { get; set; }

    public CuentaDeMercadoPago? Cuenta { get; set; } = new("MPE");

    public Task<OrdenCreada> CrearOrdenAsync(string accessToken, SolicitudDeOrden solicitud, CancellationToken cancelacion)
    {
        if (Caida)
        {
            throw new PasarelaNoDisponibleException("Mercado Pago no respondió.");
        }

        OrdenesCreadas.Add((accessToken, solicitud));
        var id = $"ORD{OrdenesCreadas.Count:D3}";
        return Task.FromResult(new OrdenCreada(id, $"https://pago.ejemplo/checkout/{id}"));
    }

    /// <summary>Se ejecuta antes de cada consulta (para simular lo que otra ejecución hace en paralelo).</summary>
    public Action? AntesDeConsultar { get; set; }

    public Task<OrdenConsultada?> ConsultarOrdenAsync(string accessToken, string ordenId, CancellationToken cancelacion)
    {
        AntesDeConsultar?.Invoke();
        TokensDeConsulta.Add(accessToken);
        if (Caida)
        {
            throw new PasarelaNoDisponibleException("Mercado Pago no respondió.");
        }

        return Task.FromResult(Ordenes.GetValueOrDefault(ordenId));
    }

    public Task<CuentaDeMercadoPago?> VerificarCuentaAsync(string accessToken, CancellationToken cancelacion)
    {
        if (Caida)
        {
            throw new PasarelaNoDisponibleException("Mercado Pago no respondió.");
        }

        return Task.FromResult(Cuenta);
    }
}

internal sealed class EnlacesDePagoFalsos : IEnlacesDePago
{
    public string RetornoDePago(string subdominio, Guid expedienteId) => $"https://{subdominio}.ejemplo/pago/retorno?expediente={expedienteId}";

    public string NotificacionDePago(string subdominio) => $"https://{subdominio}.ejemplo/api/pagos/notificaciones/mercadopago";
}
