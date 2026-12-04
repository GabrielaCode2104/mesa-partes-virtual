using System.Globalization;
using MesaPartes.Application.Pagos;
using MesaPartes.Application.Tests.Presentacion;
using MesaPartes.Application.Tramites;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Constancias;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tests.Pagos;

/// <summary>
/// T259 (FR-216 a FR-225, FR-254, R-202, R-203, R-222): casos de uso de Application de los pagos con puertos en memoria: iniciar
/// con el costo congelado, consultar el estado guardado, procesar la notificación de la orden de forma idempotente y guardar las
/// credenciales sin devolverlas. Fallan hasta que T269 cree <c>Application.Pagos</c> y el puerto <c>IPasarelaDePagos</c>.
/// </summary>
public sealed class PagosTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Area = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero); // martes 10:00 en Lima
    private const string Token = "APP_USR-123456-token-de-la-institucion";
    private const string Secreto = "secreto-del-webhook";

    private readonly RepositorioDePagosFalso _repositorio = new();
    private readonly PasarelaFalsa _pasarela = new();
    private readonly AuditoriaDePresentacionFalsa _auditoria = new();
    private readonly BandejaFalsa _bandeja = new();
    private readonly RelojDePresentacion _reloj = new(Ahora);
    private readonly ServicioDePagos _pagos;
    private readonly ProcesadorDeNotificacionesDePago _procesador;
    private readonly ServicioDeCredencialesDePago _credenciales;
    private readonly Guid _solicitante = Guid.NewGuid();
    private readonly Expediente _expediente;

    public PagosTests()
    {
        var contexto = new ContextoDePresentacionFalso(Institucion);
        var enlaces = new EnlacesDePagoFalsos();
        _pagos = new ServicioDePagos(_repositorio, _pasarela, enlaces, _auditoria, _reloj);
        _procesador = new ProcesadorDeNotificacionesDePago(
            _repositorio, _pasarela, new CalendarioFalso(), new GeneradorDeCodigosFalso(), _bandeja, _auditoria, contexto, _reloj);
        _credenciales = new ServicioDeCredencialesDePago(_repositorio, _pasarela, enlaces, _auditoria, contexto, _reloj);
        _repositorio.Credenciales = CredencialesDePago.Crear(Institucion, ModoDePago.Prueba, Token, Secreto, Guid.NewGuid(), Ahora).Valor;
        _repositorio.EventosDeAuditoria = () => _auditoria.Eventos.Count;
        _expediente = NuevoExpediente(25.50m);
    }

    private Expediente NuevoExpediente(decimal costo)
    {
        var tramite = Tramite.Crear(Institucion, "Certificado de estudios", "Certificado.", Dinero.Crear(costo).Valor, 3, Area,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Area, AccionDePaso.RevisarRequisitos)]).Valor;
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        var expediente = Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 31), TramiteCongelado.Desde(tramite), _solicitante,
            Guid.NewGuid(), Ahora.AddHours(-1), horario, new HashSet<DateOnly>()).Valor.Expediente;
        _repositorio.Agregar(expediente);
        return expediente;
    }

    private async Task<PagoIniciadoVista> IniciarAsync(Expediente? expediente = null)
    {
        var iniciado = await _pagos.IniciarAsync(_solicitante, (expediente ?? _expediente).Id, CancellationToken.None);
        Assert.True(iniciado.EsExito, iniciado.Error?.Codigo);
        return iniciado.Valor;
    }

    /// <summary>La orden que devolverá la consulta, con lo que diga la prueba (por defecto, la del pago y acreditada).</summary>
    private OrdenConsultada PrepararOrden(
        Pago pago, string status = "processed", string? detalle = "accredited", decimal? monto = null, string moneda = "PEN", string? referencia = null)
    {
        var orden = new OrdenConsultada(pago.OrdenId!, status, detalle, referencia ?? pago.Referencia, monto ?? pago.Monto.Monto, moneda, "PAY123", "credit_card");
        _pasarela.Ordenes[pago.OrdenId!] = orden;
        return orden;
    }

    private static NotificacionDePago Firmada(string ordenId, string requestId = "req-1", string? tipo = "order", string secreto = Secreto, DateTimeOffset? cuando = null)
    {
        var ts = (cuando ?? Ahora).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var firma = FirmaDeWebhook.Calcular(secreto, FirmaDeWebhook.Manifiesto(ordenId, requestId, ts));
        return new NotificacionDePago(ordenId, tipo, FirmaDeWebhook.Encabezado(ts, firma), requestId);
    }

    private Task<ResultadoDeNotificacion> ProcesarAsync(NotificacionDePago notificacion)
        => _procesador.ProcesarAsync(notificacion, CancellationToken.None);

    private async Task<Pago> PagoIniciadoAsync()
    {
        var iniciado = await IniciarAsync();
        return _repositorio.Pagos.Single(p => p.Id == iniciado.PagoId);
    }

    // ---------- iniciar (FR-216 a FR-218) ----------

    [Fact]
    public async Task Iniciar_crea_la_orden_con_el_costo_congelado_y_la_referencia_del_intento()
    {
        var iniciado = await IniciarAsync();

        var pago = Assert.Single(_repositorio.Pagos);
        var (token, solicitud) = Assert.Single(_pasarela.OrdenesCreadas);
        Assert.Equal(Token, token);
        Assert.Equal(_expediente.CostoCongelado, solicitud.Monto);
        Assert.Equal(pago.Referencia, solicitud.Referencia);
        Assert.Equal(pago.Id, solicitud.ClaveDeIdempotencia);
        Assert.Equal("Certificado de estudios", solicitud.Concepto);
        Assert.Contains("/pago/retorno", solicitud.UrlDeRetorno, StringComparison.Ordinal);
        Assert.Equal("ORD001", pago.OrdenId);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.Equal(pago.Id, iniciado.PagoId);
        Assert.Equal("https://pago.ejemplo/checkout/ORD001", iniciado.UrlDePago);
        Assert.Equal(ModoDePago.Prueba, iniciado.Modo);
        Assert.Equal("25.50", iniciado.Monto);
        Assert.False(iniciado.Reutilizado);
        Assert.Equal(iniciado.UrlDePago, pago.UrlDePago);
        Assert.Equal(Ahora, pago.EstadoCambiadoEn);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoIniciado && e.EntidadId == pago.Id);
    }

    [Fact]
    public async Task La_orden_no_lleva_datos_personales_del_solicitante()
    {
        await IniciarAsync();

        var (_, solicitud) = Assert.Single(_pasarela.OrdenesCreadas);
        var texto = solicitud.ToString();
        Assert.DoesNotContain(_solicitante.ToString(), texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rosa", texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ReferenciaDeExpediente.Longitud, solicitud.Referencia.Length);
    }

    [Fact]
    public async Task Con_la_pasarela_simulada_el_pago_queda_en_modo_simulado()
    {
        _pasarela.EsSimulada = true;

        var iniciado = await IniciarAsync();

        Assert.Equal(ModoDePago.Simulado, iniciado.Modo);
        Assert.Equal(ModoDePago.Simulado, Assert.Single(_repositorio.Pagos).Modo);
    }

    // ---------- un solo intento vigente (T362, FR-277) ----------

    [Fact]
    public async Task Un_intento_pendiente_de_menos_de_24_horas_se_reutiliza_sin_llamar_a_la_pasarela()
    {
        var primero = await IniciarAsync();
        _reloj.AhoraUtc = Ahora.AddHours(24).AddSeconds(-1);

        var segundo = await IniciarAsync();

        Assert.False(primero.Reutilizado);
        Assert.True(segundo.Reutilizado);
        Assert.Equal(primero.PagoId, segundo.PagoId);
        Assert.Equal(primero.UrlDePago, segundo.UrlDePago);
        Assert.Equal(primero.Monto, segundo.Monto);
        Assert.Single(_repositorio.Pagos);
        Assert.Single(_pasarela.OrdenesCreadas);
        Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoIniciado);
    }

    [Fact]
    public async Task Un_intento_pendiente_de_24_horas_ya_vencio_y_se_crea_uno_nuevo()
    {
        var primero = await IniciarAsync();
        _reloj.AhoraUtc = Ahora.AddHours(24);

        var segundo = await IniciarAsync();

        Assert.False(segundo.Reutilizado);
        Assert.NotEqual(primero.PagoId, segundo.PagoId);
        Assert.Equal(2, _repositorio.Pagos.Select(p => p.Referencia).Distinct().Count());
        Assert.Equal(2, _pasarela.OrdenesCreadas.Count);
    }

    [Fact]
    public async Task Al_crear_un_intento_nuevo_el_pendiente_vencido_pierde_su_direccion_y_sigue_pendiente()
    {
        var primero = await PagoIniciadoAsync();
        _reloj.AhoraUtc = Ahora.AddHours(24);

        var segundo = await IniciarAsync();

        Assert.False(segundo.Reutilizado);
        Assert.Null(primero.UrlDePago);
        Assert.Equal(EstadoDePago.Pendiente, primero.Estado);
        Assert.Equal(0, _repositorio.ChoquesConElIndice);
    }

    // ---------- carrera de solicitudes simultáneas (T385, enmienda 10) ----------

    [Fact]
    public async Task Si_otra_solicitud_guardo_su_intento_primero_se_devuelve_el_ganador_reutilizado()
    {
        var ganador = Pago.Iniciar(_expediente, ModoDePago.Prueba, Ahora).Valor;
        ganador.AsignarOrden("ORD-GANADORA", "https://pago.ejemplo/checkout/ORD-GANADORA");
        _repositorio.GanadorDeLaCarrera = ganador;

        var iniciado = await IniciarAsync();

        Assert.True(iniciado.Reutilizado);
        Assert.Equal(ganador.Id, iniciado.PagoId);
        Assert.Equal("https://pago.ejemplo/checkout/ORD-GANADORA", iniciado.UrlDePago);
        Assert.Equal(1, _repositorio.ChoquesConElIndice);
        Assert.Equal(ganador, Assert.Single(_repositorio.Pagos));
    }

    [Fact]
    public async Task Tras_un_rechazo_se_crea_un_intento_nuevo()
    {
        var rechazado = await PagoIniciadoAsync();
        PrepararOrden(rechazado, "failed", "insufficient_amount");
        await ProcesarAsync(Firmada(rechazado.OrdenId!));

        var nuevo = await IniciarAsync();

        Assert.False(nuevo.Reutilizado);
        Assert.NotEqual(rechazado.Id, nuevo.PagoId);
        Assert.Equal(2, _pasarela.OrdenesCreadas.Count);
    }

    [Fact]
    public async Task Sin_credenciales_responde_pagos_no_habilitados_y_no_crea_orden()
    {
        _repositorio.Credenciales = null;

        var resultado = await _pagos.IniciarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.Equal("pagos_no_habilitados", resultado.Error!.Codigo);
        Assert.Empty(_pasarela.OrdenesCreadas);
        Assert.Empty(_repositorio.Pagos);
    }

    [Fact]
    public async Task Un_expediente_gratuito_responde_pago_no_pendiente()
    {
        var gratuito = NuevoExpediente(0m);

        var resultado = await _pagos.IniciarAsync(_solicitante, gratuito.Id, CancellationToken.None);

        Assert.Equal("pago_no_pendiente", resultado.Error!.Codigo);
        Assert.Empty(_pasarela.OrdenesCreadas);
    }

    [Fact]
    public async Task El_expediente_de_otro_solicitante_no_se_encuentra()
    {
        var resultado = await _pagos.IniciarAsync(Guid.NewGuid(), _expediente.Id, CancellationToken.None);

        Assert.Equal(TipoDeError.NoEncontrado, resultado.Error!.Tipo);
        Assert.Empty(_pasarela.OrdenesCreadas);
    }

    [Fact]
    public async Task Con_la_institucion_desactivada_no_se_crean_pagos_nuevos()
    {
        _repositorio.InstitucionActiva = false;

        var resultado = await _pagos.IniciarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.Equal("institucion_no_disponible", resultado.Error!.Codigo);
        Assert.Empty(_pasarela.OrdenesCreadas);
    }

    [Fact]
    public async Task Si_mercado_pago_no_responde_responde_pasarela_no_disponible_y_no_se_guarda_ningun_pago()
    {
        // P120: un fallo con código (503) y mensaje en español, nunca una excepción sin código.
        _pasarela.Caida = true;

        var resultado = await _pagos.IniciarAsync(_solicitante, _expediente.Id, CancellationToken.None);

        Assert.Equal("pasarela_no_disponible", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.ServicioNoDisponible, resultado.Error.Tipo);
        Assert.Equal(ErroresDelModuloDos.Obtener("pasarela_no_disponible").Mensaje, resultado.Error.Mensaje);
        Assert.Empty(_repositorio.Pagos);
    }

    // ---------- estado guardado (FR-220) ----------

    [Fact]
    public async Task El_estado_sin_intentos_es_sin_pago()
    {
        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Equal("sin_pago", estado.Estado);
        Assert.Equal(EstadoDeExpediente.PendientePago, estado.ExpedienteEstado);
        Assert.Null(estado.ConstanciaPagoId);
    }

    [Fact]
    public async Task El_estado_solo_lee_lo_guardado_y_no_consulta_al_proveedor()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago); // aunque el proveedor ya lo tenga aprobado, sin webhook sigue pendiente

        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Equal(EstadoDePago.Pendiente, estado.Estado);
        Assert.Empty(_pasarela.TokensDeConsulta);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
    }

    [Fact]
    public async Task El_estado_de_un_rechazo_trae_el_motivo_en_lenguaje_simple()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago, "failed", "insufficient_amount");
        await ProcesarAsync(Firmada(pago.OrdenId!));

        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Equal(EstadoDePago.Rechazado, estado.Estado);
        Assert.Equal("La tarjeta no tiene fondos suficientes.", estado.MotivoRechazo);
        Assert.Null(estado.PagoAprobado);
    }

    [Fact]
    public async Task El_estado_de_un_pago_aprobado_trae_monto_fecha_medio_simple_y_numero_de_operacion()
    {
        // T369 (enmienda 9, FR-283): para la pantalla 43, sin datos de la tarjeta ni del pagador.
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        await ProcesarAsync(Firmada(pago.OrdenId!));

        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Equal(EstadoDePago.Aprobado, estado.Estado);
        var aprobado = Assert.IsType<PagoAprobadoVista>(estado.PagoAprobado);
        Assert.Equal("25.50", aprobado.Monto);
        Assert.Equal(Ahora, aprobado.AprobadoEn);
        Assert.Equal(MedioDePago.Tarjeta, aprobado.Medio);
        Assert.Equal("PAY123", aprobado.NumeroOperacion);
    }

    [Fact]
    public async Task El_historial_de_intentos_va_del_mas_reciente_al_mas_antiguo_con_su_ultimo_cambio_y_el_motivo_simple()
    {
        // T370 (enmienda 9, FR-284): el seguimiento cuenta cada intento en lenguaje simple.
        var primero = await PagoIniciadoAsync();
        _reloj.AhoraUtc = Ahora.AddMinutes(12);
        PrepararOrden(primero, "failed", "rejected_by_issuer");
        await ProcesarAsync(Firmada(primero.OrdenId!, cuando: _reloj.AhoraUtc));
        _reloj.AhoraUtc = Ahora.AddMinutes(20);
        var segundo = await PagoIniciadoAsync();

        var intentos = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor.Intentos;

        Assert.Equal(2, intentos.Count);
        Assert.Equal(new IntentoDePagoVista(EstadoDePago.Pendiente, segundo.CreadoEn, null), intentos[0]);
        Assert.Equal(new IntentoDePagoVista(EstadoDePago.Rechazado, Ahora.AddMinutes(12), "El banco emisor rechazó el pago."), intentos[1]);
    }

    [Fact]
    public async Task Sin_intentos_el_historial_esta_vacio()
    {
        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Empty(estado.Intentos);
    }

    [Fact]
    public async Task Un_pago_pendiente_no_trae_datos_de_pago_aprobado()
    {
        await PagoIniciadoAsync();

        var estado = (await _pagos.ObtenerEstadoAsync(_solicitante, _expediente.Id, CancellationToken.None)).Valor;

        Assert.Null(estado.PagoAprobado);
    }

    [Fact]
    public async Task El_estado_de_otro_solicitante_no_se_encuentra()
    {
        var resultado = await _pagos.ObtenerEstadoAsync(Guid.NewGuid(), _expediente.Id, CancellationToken.None);

        Assert.Equal(TipoDeError.NoEncontrado, resultado.Error!.Tipo);
    }

    // ---------- notificación (FR-219, FR-221, R-202) ----------

    [Fact]
    public async Task Una_notificacion_valida_aprueba_y_aplica_los_efectos_una_vez()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!));

        Assert.Equal(ResultadoDeNotificacion.Aplicada, resultado);
        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
        Assert.Equal("PAY123", pago.PagoProveedorId);
        Assert.Equal("credit_card", pago.MedioPago);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
        Assert.Equal(Ahora, _expediente.InicioPlazoEn);
        var movimiento = Assert.Single(_repositorio.Movimientos);
        Assert.Equal(AccionDeMovimiento.PagoAprobado, movimiento.Accion);
        Assert.Null(movimiento.ActorId);
        var constancia = Assert.Single(_repositorio.Constancias);
        Assert.Equal(TipoDeConstancia.Pago, constancia.Tipo);
        Assert.Equal(pago.Id, constancia.ReferenciaId);
        var evento = Assert.Single(_repositorio.Eventos);
        Assert.Equal(ResultadoDeEventoDePago.Aplicado, evento.Resultado);
        Assert.Equal("req-1", evento.XRequestId);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoAprobado && e.EntidadId == pago.Id);
        var aviso = Assert.Single(_bandeja.Mensajes);
        Assert.Equal(PlantillasDePagos.PagoAprobado, aviso.Plantilla);
        Assert.Equal("rosa@ejemplo.pe", aviso.Destinatario);
        Assert.Equal(1, _bandeja.Publicaciones);
        Assert.Equal([Token], _pasarela.TokensDeConsulta);
    }

    [Fact]
    public async Task El_mismo_mensaje_repetido_es_duplicado_sin_consultar_ni_repetir_efectos()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        await ProcesarAsync(Firmada(pago.OrdenId!));

        for (var i = 0; i < 9; i++)
        {
            Assert.Equal(ResultadoDeNotificacion.Duplicada, await ProcesarAsync(Firmada(pago.OrdenId!)));
        }

        Assert.Single(_pasarela.TokensDeConsulta);
        Assert.Single(_repositorio.Movimientos);
        Assert.Single(_repositorio.Constancias);
        Assert.Single(_repositorio.Eventos);
        Assert.Single(_bandeja.Mensajes);
    }

    [Fact]
    public async Task Otro_mensaje_del_mismo_pago_aprobado_no_repite_los_efectos()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        await ProcesarAsync(Firmada(pago.OrdenId!, "req-1"));

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!, "req-2"));

        Assert.Equal(ResultadoDeNotificacion.Duplicada, resultado);
        Assert.Single(_repositorio.Movimientos);
        Assert.Single(_repositorio.Constancias);
        Assert.Equal(2, _repositorio.Eventos.Count);
        Assert.Equal(ResultadoDeEventoDePago.Duplicado, _repositorio.Eventos[1].Resultado);
    }

    [Fact]
    public async Task Si_otra_ejecucion_confirmo_el_mismo_evento_primero_se_revierte_y_no_publica_avisos()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        // Otra ejecución en paralelo confirma el mismo evento entre la comprobación inicial y la confirmación de esta.
        var ganador = EventoDePago.Registrar(Institucion, pago.OrdenId!, "req-carrera", ResultadoDeEventoDePago.Aplicado, Ahora);
        _pasarela.AntesDeConsultar = () => _repositorio.Eventos.Add(ganador);

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!, "req-carrera"));

        Assert.Equal(ResultadoDeNotificacion.Duplicada, resultado);
        Assert.Empty(_repositorio.Movimientos);
        Assert.Equal(0, _bandeja.Publicaciones);
        Assert.Equal(1, _repositorio.TransaccionesRevertidas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ts=1,v1=00")]
    public async Task Una_firma_ausente_o_invalida_no_consulta_ni_cambia_nada_y_se_audita(string? encabezado)
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        var guardadosAntes = _repositorio.Guardados;

        var resultado = await ProcesarAsync(new NotificacionDePago(pago.OrdenId, "order", encabezado, "req-1"));

        Assert.Equal(ResultadoDeNotificacion.FirmaInvalida, resultado);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.Empty(_pasarela.TokensDeConsulta);
        Assert.Empty(_repositorio.Eventos);
        var auditado = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoWebhookRechazado);
        Assert.Equal(ResultadoDeAuditoria.Fallo, auditado.Resultado);
        // T261: la auditoría del rechazo se guarda (antes solo quedaba registrada en memoria y se perdía en la API real).
        Assert.Equal(guardadosAntes + 1, _repositorio.Guardados);
    }

    [Fact]
    public async Task Sin_x_request_id_se_rechaza()
    {
        var pago = await PagoIniciadoAsync();
        var firmada = Firmada(pago.OrdenId!);

        var resultado = await ProcesarAsync(firmada with { XRequestId = null });

        Assert.Equal(ResultadoDeNotificacion.FirmaInvalida, resultado);
    }

    [Fact]
    public async Task Un_ts_antiguo_se_rechaza()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!, cuando: Ahora.AddMinutes(-10)));

        Assert.Equal(ResultadoDeNotificacion.FirmaInvalida, resultado);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
    }

    [Fact]
    public async Task La_firma_con_el_secreto_de_otra_institucion_se_rechaza()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);

        Assert.Equal(ResultadoDeNotificacion.FirmaInvalida, await ProcesarAsync(Firmada(pago.OrdenId!, secreto: "secreto-de-otra")));
    }

    [Fact]
    public async Task Sin_credenciales_la_notificacion_se_rechaza()
    {
        var pago = await PagoIniciadoAsync();
        _repositorio.Credenciales = null;

        Assert.Equal(ResultadoDeNotificacion.FirmaInvalida, await ProcesarAsync(Firmada(pago.OrdenId!)));
    }

    [Theory]
    [InlineData(30.00, "PEN")]
    [InlineData(25.49, "PEN")]
    [InlineData(25.50, "USD")]
    public async Task Un_monto_o_una_moneda_distintos_no_aprueban_y_quedan_para_revision(double monto, string moneda)
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago, monto: (decimal)monto, moneda: moneda);

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!));

        Assert.Equal(ResultadoDeNotificacion.Discrepancia, resultado);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.True(pago.RequiereRevision);
        Assert.Equal(EstadoDeExpediente.PendientePago, _expediente.Estado);
        Assert.Equal(ResultadoDeEventoDePago.Discrepancia, Assert.Single(_repositorio.Eventos).Resultado);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoWebhookDiscrepancia);
        Assert.Empty(_repositorio.Constancias);
    }

    [Fact]
    public async Task Una_orden_que_no_es_la_del_pago_de_su_referencia_es_discrepancia()
    {
        var pago = await PagoIniciadoAsync();
        var orden = PrepararOrden(pago);
        _pasarela.Ordenes["ORD-OTRA"] = orden with { OrdenId = "ORD-OTRA" };

        Assert.Equal(ResultadoDeNotificacion.Discrepancia, await ProcesarAsync(Firmada("ORD-OTRA")));
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
    }

    [Fact]
    public async Task Una_referencia_desconocida_se_ignora_sin_revelar_nada()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago, referencia: ReferenciaDeExpediente.Desde(Guid.NewGuid()));

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!));

        Assert.Equal(ResultadoDeNotificacion.Ignorada, resultado);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.Equal(ResultadoDeEventoDePago.Ignorado, Assert.Single(_repositorio.Eventos).Resultado);
    }

    [Fact]
    public async Task Una_orden_que_no_existe_se_ignora()
    {
        Assert.Equal(ResultadoDeNotificacion.Ignorada, await ProcesarAsync(Firmada("ORD-NO-EXISTE")));
    }

    [Fact]
    public async Task Un_tipo_de_evento_que_no_es_de_ordenes_se_ignora_sin_consultar()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);

        var resultado = await ProcesarAsync(Firmada(pago.OrdenId!, tipo: "payment"));

        Assert.Equal(ResultadoDeNotificacion.Ignorada, resultado);
        Assert.Empty(_pasarela.TokensDeConsulta);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
    }

    [Fact]
    public async Task Si_mercado_pago_no_responde_no_cambia_nada_ni_guarda_el_evento_para_que_el_reintento_se_procese()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        _pasarela.Caida = true;

        Assert.Equal(ResultadoDeNotificacion.ProveedorNoDisponible, await ProcesarAsync(Firmada(pago.OrdenId!)));
        Assert.Empty(_repositorio.Eventos);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);

        _pasarela.Caida = false;
        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(pago.OrdenId!)));
        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
    }

    [Fact]
    public async Task Un_rechazo_se_registra_y_luego_el_mismo_pago_se_puede_aprobar()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago, "failed", "rejected_by_issuer");
        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(pago.OrdenId!, "req-1")));
        Assert.Equal(EstadoDePago.Rechazado, pago.Estado);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoRechazado);
        Assert.Equal(EstadoDeExpediente.PendientePago, _expediente.Estado);

        PrepararOrden(pago);
        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(pago.OrdenId!, "req-2")));

        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
        Assert.Equal(EstadoDeExpediente.EnRevision, _expediente.Estado);
    }

    [Fact]
    public async Task Un_estado_desconocido_no_aprueba_y_queda_para_revision()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago, "estado_nuevo", "x");

        await ProcesarAsync(Firmada(pago.OrdenId!));

        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.True(pago.RequiereRevision);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoRequiereRevision);
    }

    [Fact]
    public async Task Un_segundo_pago_aprobado_del_mismo_expediente_queda_para_reembolsar()
    {
        var primero = await PagoIniciadoAsync();
        _reloj.AhoraUtc = Ahora.AddHours(24); // T362: el segundo intento solo se crea cuando la orden del primero venció
        var segundo = await PagoIniciadoAsync();
        PrepararOrden(primero);
        PrepararOrden(segundo);
        await ProcesarAsync(Firmada(primero.OrdenId!, cuando: _reloj.AhoraUtc));

        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(segundo.OrdenId!, "req-2", cuando: _reloj.AhoraUtc)));

        Assert.Equal(EstadoDePago.Aprobado, segundo.Estado);
        Assert.True(segundo.RequiereReembolso);
        Assert.False(primero.RequiereReembolso);
        Assert.Single(_repositorio.Movimientos);
        Assert.Single(_repositorio.Constancias);
    }

    [Fact]
    public async Task Un_pago_aprobado_de_un_expediente_que_ya_no_espera_pago_se_registra_sin_cambiarlo()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        // El expediente salió de pendiente_pago por otro camino (en el corte 6 será el archivo automático).
        var horario = HorarioDeAtencion.Crear([.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;
        _expediente.RegistrarPagoAprobado(Ahora, horario, new HashSet<DateOnly>(), 2);
        var version = _expediente.Version;

        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(pago.OrdenId!)));

        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
        Assert.True(pago.RequiereReembolso);
        Assert.Equal(version, _expediente.Version);
        Assert.Contains(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.PagoTardioRegistrado);
    }

    [Fact]
    public async Task Con_la_institucion_desactivada_los_webhooks_se_siguen_procesando()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        _repositorio.InstitucionActiva = false;

        Assert.Equal(ResultadoDeNotificacion.Aplicada, await ProcesarAsync(Firmada(pago.OrdenId!)));
    }

    [Fact]
    public async Task Ningun_registro_de_auditoria_lleva_el_token_ni_el_secreto()
    {
        var pago = await PagoIniciadoAsync();
        PrepararOrden(pago);
        await ProcesarAsync(Firmada(pago.OrdenId!));
        await ProcesarAsync(new NotificacionDePago(pago.OrdenId, "order", "ts=1,v1=00", "req-x"));

        foreach (var evento in _auditoria.Eventos)
        {
            Assert.DoesNotContain(Token, evento.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(Secreto, evento.ToString(), StringComparison.Ordinal);
        }
    }

    // ---------- credenciales (FR-223, R-203) ----------

    private Task<Resultado<EstadoDeCredencialesVista>> GuardarAsync(string token = "APP_USR-nuevo-token-9f3c", string rol = Roles.AdministradorDeInstitucion)
        => _credenciales.GuardarAsync(Guid.NewGuid(), rol, new EntradaDeCredencialesDePago(token, "secreto-nuevo", ModoDePago.Prueba), CancellationToken.None);

    [Fact]
    public async Task Guardar_verifica_la_cuenta_de_peru_guarda_y_devuelve_solo_el_final_del_token()
    {
        var estado = (await GuardarAsync()).Valor;

        Assert.True(estado.Configuradas);
        Assert.Equal(ModoDePago.Prueba, estado.Modo);
        Assert.Equal("9f3c", estado.TokenFin);
        Assert.Equal(Ahora, estado.VerificadasEn);
        Assert.Equal("https://colegio.ejemplo/api/pagos/notificaciones/mercadopago", estado.UrlDeNotificacion);
        Assert.Equal("APP_USR-nuevo-token-9f3c", _repositorio.Credenciales!.AccessTokenEnClaro);
        Assert.DoesNotContain("APP_USR", estado.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-nuevo", estado.ToString(), StringComparison.Ordinal);
        var auditado = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.CredencialesPagoActualizadas);
        Assert.DoesNotContain("APP_USR", auditado.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-nuevo", auditado.ToString(), StringComparison.Ordinal);
        // T263: la auditoría entra en el mismo guardado que las credenciales (antes se registraba después y se perdía).
        Assert.Equal(1, Assert.Single(_repositorio.AuditoriaAlGuardar));
    }

    [Theory]
    [InlineData(false, "MPE")]
    [InlineData(true, "MLA")]
    public async Task Un_token_que_mercado_pago_no_reconoce_o_de_otro_pais_no_se_guarda(bool reconocido, string pais)
    {
        var anteriores = _repositorio.Credenciales;
        _pasarela.Cuenta = reconocido ? new CuentaDeMercadoPago(pais) : null;

        var resultado = await GuardarAsync();

        Assert.Equal("credenciales_pago_invalidas", resultado.Error!.Codigo);
        Assert.Same(anteriores, _repositorio.Credenciales);
        // T263: el intento rechazado por Mercado Pago queda auditado y guardado, sin guardar credenciales.
        var auditado = Assert.Single(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.CredencialesPagoActualizadas);
        Assert.Equal(ResultadoDeAuditoria.Fallo, auditado.Resultado);
        Assert.Equal(1, Assert.Single(_repositorio.AuditoriaAlGuardar));
    }

    [Fact]
    public async Task Si_mercado_pago_no_responde_al_verificar_las_credenciales_responde_pasarela_no_disponible_sin_guardar()
    {
        // P120: un fallo con código (503) y mensaje en español, nunca una excepción sin código.
        var anteriores = _repositorio.Credenciales;
        _pasarela.Caida = true;

        var resultado = await GuardarAsync();

        Assert.Equal("pasarela_no_disponible", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.ServicioNoDisponible, resultado.Error.Tipo);
        Assert.Same(anteriores, _repositorio.Credenciales);
        Assert.DoesNotContain(_auditoria.Eventos, e => e.Accion == CatalogoDeAcciones.CredencialesPagoActualizadas);
    }

    [Fact]
    public async Task Credenciales_vacias_no_se_verifican_ni_se_guardan()
    {
        var anteriores = _repositorio.Credenciales;

        var resultado = await GuardarAsync(token: "");

        Assert.Equal("credenciales_pago_invalidas", resultado.Error!.Codigo);
        Assert.Same(anteriores, _repositorio.Credenciales);
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.Administrado)]
    [InlineData(Roles.Superadministrador)]
    public async Task Solo_el_administrador_de_la_institucion_guarda_o_consulta(string rol)
    {
        var anteriores = _repositorio.Credenciales;

        var guardar = await GuardarAsync(rol: rol);
        var consultar = await _credenciales.ObtenerEstadoAsync(rol, CancellationToken.None);

        Assert.Equal(TipoDeError.Prohibido, guardar.Error!.Tipo);
        Assert.Equal(TipoDeError.Prohibido, consultar.Error!.Tipo);
        Assert.Same(anteriores, _repositorio.Credenciales);
    }

    [Fact]
    public async Task El_estado_sin_credenciales_dice_que_no_estan_configuradas()
    {
        _repositorio.Credenciales = null;

        var estado = (await _credenciales.ObtenerEstadoAsync(Roles.AdministradorDeInstitucion, CancellationToken.None)).Valor;

        Assert.False(estado.Configuradas);
        Assert.Null(estado.TokenFin);
        Assert.Null(estado.VerificadasEn);
    }

    [Fact]
    public async Task El_estado_con_credenciales_nunca_trae_el_token_ni_el_secreto()
    {
        var estado = (await _credenciales.ObtenerEstadoAsync(Roles.AdministradorDeInstitucion, CancellationToken.None)).Valor;

        Assert.True(estado.Configuradas);
        Assert.Equal(Token[^4..], estado.TokenFin);
        Assert.DoesNotContain(Token, estado.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secreto, estado.ToString(), StringComparison.Ordinal);
    }
}
