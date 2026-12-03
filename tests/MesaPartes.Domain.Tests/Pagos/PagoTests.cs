using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Pagos;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Pagos;

/// <summary>
/// T258 (FR-216 a FR-222, R-202, R-222; data-model.md <c>pagos.*</c>, <c>eventos_pago.*</c>, <c>credenciales_pago.*</c>): el
/// intento de pago con el costo congelado, su referencia, sus transiciones, el paso del expediente a revisión al aprobarse, el
/// evento de la notificación y las credenciales. Fallan hasta que T268 cree <c>Domain.Pagos</c>.
/// </summary>
public sealed class PagoTests
{
    private static readonly Guid Institucion = Guid.NewGuid();
    private static readonly Guid Secretaria = Guid.NewGuid();
    private static readonly Guid Solicitante = Guid.NewGuid();

    // Martes 1 de diciembre de 2026 a las 10:00 en Lima.
    private static readonly DateTimeOffset Presentado = new(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(-5));
    private static readonly DateTimeOffset Aprobado = Presentado.AddHours(2);

    private static HorarioDeAtencion Horario()
        => HorarioDeAtencion.Crear(Enumerable.Range(1, 5).Select(dia => new TramoDeAtencion(dia, new TimeOnly(8, 0), new TimeOnly(17, 0)))).Valor;

    private static Expediente ExpedienteCon(decimal costo)
    {
        var tramite = Tramite.Crear(Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(costo).Valor, 3, Secretaria,
            [new NuevoRequisito("Solicitud", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre)],
            [new NuevoPaso(Secretaria, AccionDePaso.RevisarRequisitos)]).Valor;
        return Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 12), TramiteCongelado.Desde(tramite), Solicitante,
            Guid.NewGuid(), Presentado, Horario(), new HashSet<DateOnly>()).Valor.Expediente;
    }

    private static Pago PagoPendiente(decimal costo = 25.50m)
        => Pago.Iniciar(ExpedienteCon(costo), ModoDePago.Simulado, Presentado).Valor;

    // ---------- referencia (FR-218) ----------

    [Fact]
    public void La_referencia_es_p_mas_el_uuid_sin_guiones_y_mide_33_caracteres()
    {
        var id = Guid.Parse("0193b0a1-2c3d-7e4f-8a9b-0c1d2e3f4a5b");

        var referencia = ReferenciaDeExpediente.Desde(id);

        Assert.Equal("p0193b0a12c3d7e4f8a9b0c1d2e3f4a5b", referencia);
        Assert.Equal(33, referencia.Length);
    }

    [Fact]
    public void Una_referencia_valida_se_lee_de_vuelta()
    {
        var id = Guid.NewGuid();

        Assert.True(ReferenciaDeExpediente.TryLeer(ReferenciaDeExpediente.Desde(id), out var leido));
        Assert.Equal(id, leido);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0193b0a12c3d7e4f8a9b0c1d2e3f4a5b")]
    [InlineData("P0193b0a12c3d7e4f8a9b0c1d2e3f4a5b")]
    [InlineData("p0193B0A12C3D7E4F8A9B0C1D2E3F4A5B")]
    [InlineData("p0193b0a1-2c3d-7e4f-8a9b-0c1d2e3f4a5b")]
    [InlineData("p0193b0a12c3d7e4f8a9b0c1d2e3f4a5")]
    [InlineData("p0193b0a12c3d7e4f8a9b0c1d2e3f4a5bb")]
    [InlineData("pzz93b0a12c3d7e4f8a9b0c1d2e3f4a5b")]
    public void Una_referencia_con_otro_formato_no_se_lee(string? referencia)
    {
        Assert.False(ReferenciaDeExpediente.TryLeer(referencia, out _));
    }

    // ---------- iniciar (FR-216, FR-217) ----------

    [Fact]
    public void Iniciar_usa_el_costo_congelado_en_soles_y_queda_pendiente_con_su_referencia()
    {
        var expediente = ExpedienteCon(25.50m);

        var pago = Pago.Iniciar(expediente, ModoDePago.Prueba, Presentado).Valor;

        Assert.NotEqual(Guid.Empty, pago.Id);
        Assert.Equal(Institucion, pago.InstitucionId);
        Assert.Equal(expediente.Id, pago.ExpedienteId);
        Assert.Equal(expediente.CostoCongelado, pago.Monto);
        Assert.Equal("PEN", pago.Moneda);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.Equal(ModoDePago.Prueba, pago.Modo);
        Assert.Equal(ReferenciaDeExpediente.Desde(pago.Id), pago.Referencia);
        Assert.Null(pago.OrdenId);
        Assert.False(pago.RequiereRevision);
        Assert.False(pago.RequiereReembolso);
        Assert.Equal(Presentado, pago.CreadoEn);
    }

    [Fact]
    public void No_se_inicia_un_pago_de_un_expediente_gratuito()
    {
        var resultado = Pago.Iniciar(ExpedienteCon(0m), ModoDePago.Simulado, Presentado);

        Assert.True(resultado.EsFallo);
        Assert.Equal("pago_no_pendiente", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Conflicto, resultado.Error.Tipo);
    }

    [Fact]
    public void No_se_inicia_un_pago_de_un_expediente_que_ya_no_espera_pago()
    {
        var expediente = ExpedienteCon(10m);
        expediente.RegistrarPagoAprobado(Aprobado, Horario(), new HashSet<DateOnly>(), 2);

        var resultado = Pago.Iniciar(expediente, ModoDePago.Simulado, Presentado);

        Assert.Equal("pago_no_pendiente", resultado.Error!.Codigo);
    }

    [Fact]
    public void Un_modo_desconocido_no_se_acepta()
    {
        Assert.Throws<ArgumentException>(() => Pago.Iniciar(ExpedienteCon(10m), "real", Presentado));
    }

    [Fact]
    public void La_orden_se_asigna_una_sola_vez()
    {
        var pago = PagoPendiente();

        pago.AsignarOrden("ORD01ABC");

        Assert.Equal("ORD01ABC", pago.OrdenId);
        Assert.Throws<InvalidOperationException>(() => pago.AsignarOrden("ORD02"));
    }

    // ---------- intento vigente e historial (T362, FR-277, FR-284) ----------

    [Fact]
    public void Un_pendiente_con_direccion_de_pago_esta_vigente_menos_de_24_horas()
    {
        var pago = PagoPendiente();
        pago.AsignarOrden("ORD01", "https://pago.ejemplo/checkout/ORD01");

        Assert.Equal("https://pago.ejemplo/checkout/ORD01", pago.UrlDePago);
        Assert.Equal(Presentado, pago.EstadoCambiadoEn);
        Assert.True(pago.EstaVigente(Presentado.AddHours(24).AddSeconds(-1)));
        Assert.False(pago.EstaVigente(Presentado.AddHours(24)));
    }

    [Fact]
    public void Sin_direccion_de_pago_o_fuera_de_pendiente_no_esta_vigente()
    {
        var sinDireccion = PagoPendiente();
        sinDireccion.AsignarOrden("ORD01");
        var rechazado = PagoPendiente();
        rechazado.AsignarOrden("ORD02", "https://pago.ejemplo/checkout/ORD02");
        rechazado.Aplicar(new EstadoTraducido(EstadoDePago.Rechazado, false), "failed", null, null, Presentado.AddMinutes(5));

        Assert.False(sinDireccion.EstaVigente(Presentado));
        Assert.False(rechazado.EstaVigente(Presentado.AddMinutes(6)));
        Assert.Equal(Presentado.AddMinutes(5), rechazado.EstadoCambiadoEn);
    }

    [Fact]
    public void Solo_un_pendiente_vencido_olvida_la_direccion_de_su_orden_y_sigue_pendiente()
    {
        var pago = PagoPendiente();
        pago.AsignarOrden("ORD01", "https://pago.ejemplo/checkout/ORD01");

        Assert.False(pago.OlvidarOrdenVencida(Presentado.AddHours(23)));
        Assert.NotNull(pago.UrlDePago);

        Assert.True(pago.OlvidarOrdenVencida(Presentado.AddHours(24)));
        Assert.Null(pago.UrlDePago);
        Assert.Equal(EstadoDePago.Pendiente, pago.Estado);
        Assert.False(pago.OlvidarOrdenVencida(Presentado.AddHours(25)));
    }

    [Fact]
    public void Un_estado_repetido_no_mueve_la_hora_del_ultimo_cambio()
    {
        var pago = PagoPendiente();

        pago.Aplicar(new EstadoTraducido(EstadoDePago.Pendiente, false), "action_required", null, null, Presentado.AddMinutes(3));

        Assert.Equal(Presentado, pago.EstadoCambiadoEn);
    }

    // ---------- transiciones (data-model.md, pagos) ----------

    [Fact]
    public void Pendiente_a_aprobado_cambia_y_guarda_lo_que_informa_el_proveedor_sin_datos_del_pagador()
    {
        var pago = PagoPendiente();

        var cambio = pago.Aplicar(new EstadoTraducido(EstadoDePago.Aprobado, false), "processed/accredited", "PAY01", "credit_card");

        Assert.True(cambio.CambioDeEstado);
        Assert.Equal(EstadoDePago.Pendiente, cambio.EstadoAnterior);
        Assert.Equal(EstadoDePago.Aprobado, pago.Estado);
        Assert.Equal("processed/accredited", pago.EstadoProveedor);
        Assert.Equal("PAY01", pago.PagoProveedorId);
        Assert.Equal("credit_card", pago.MedioPago);
    }

    [Theory]
    [InlineData(EstadoDePago.Pendiente, EstadoDePago.Rechazado, true)]
    [InlineData(EstadoDePago.Pendiente, EstadoDePago.Pendiente, false)]
    [InlineData(EstadoDePago.Rechazado, EstadoDePago.Aprobado, true)]
    [InlineData(EstadoDePago.Rechazado, EstadoDePago.Rechazado, false)]
    [InlineData(EstadoDePago.Aprobado, EstadoDePago.Aprobado, false)]
    [InlineData(EstadoDePago.Aprobado, EstadoDePago.Reembolsado, true)]
    public void Las_transiciones_permitidas_cambian_y_las_repetidas_no(string desde, string hacia, bool cambia)
    {
        var pago = PagoEn(desde);

        var cambio = pago.Aplicar(new EstadoTraducido(hacia, false), null, null, null);

        Assert.Equal(cambia, cambio.CambioDeEstado);
        Assert.Equal(hacia, pago.Estado);
        Assert.False(pago.RequiereRevision);
    }

    [Theory]
    [InlineData(EstadoDePago.Aprobado, EstadoDePago.Pendiente)]
    [InlineData(EstadoDePago.Aprobado, EstadoDePago.Rechazado)]
    [InlineData(EstadoDePago.Rechazado, EstadoDePago.Pendiente)]
    [InlineData(EstadoDePago.Pendiente, EstadoDePago.Reembolsado)]
    [InlineData(EstadoDePago.Reembolsado, EstadoDePago.Aprobado)]
    [InlineData(EstadoDePago.Reembolsado, EstadoDePago.Pendiente)]
    public void Un_pago_no_retrocede_y_queda_para_revision(string desde, string hacia)
    {
        var pago = PagoEn(desde);

        var cambio = pago.Aplicar(new EstadoTraducido(hacia, false), null, null, null);

        Assert.False(cambio.CambioDeEstado);
        Assert.Equal(desde, pago.Estado);
        Assert.True(pago.RequiereRevision);
    }

    [Fact]
    public void La_marca_de_revision_del_traductor_se_conserva_aunque_el_estado_no_cambie()
    {
        var pago = PagoPendiente();

        pago.Aplicar(new EstadoTraducido(EstadoDePago.Pendiente, true), "estado_nuevo/x", null, null);
        pago.Aplicar(new EstadoTraducido(EstadoDePago.Pendiente, false), "created/created", null, null);

        Assert.True(pago.RequiereRevision);
    }

    [Fact]
    public void Las_marcas_de_revision_y_de_reembolso_se_pueden_poner()
    {
        var pago = PagoPendiente();

        pago.MarcarRequiereRevision();
        pago.MarcarRequiereReembolso();

        Assert.True(pago.RequiereRevision);
        Assert.True(pago.RequiereReembolso);
    }

    private static Pago PagoEn(string estado)
    {
        var pago = PagoPendiente();
        switch (estado)
        {
            case EstadoDePago.Aprobado:
                pago.Aplicar(new EstadoTraducido(EstadoDePago.Aprobado, false), null, null, null);
                break;
            case EstadoDePago.Rechazado:
                pago.Aplicar(new EstadoTraducido(EstadoDePago.Rechazado, false), null, null, null);
                break;
            case EstadoDePago.Reembolsado:
                pago.Aplicar(new EstadoTraducido(EstadoDePago.Aprobado, false), null, null, null);
                pago.Aplicar(new EstadoTraducido(EstadoDePago.Reembolsado, false), null, null, null);
                break;
        }

        Assert.Equal(estado, pago.Estado);
        return pago;
    }

    // ---------- efecto en el expediente (PA-03, FR-213) ----------

    [Fact]
    public void Con_el_pago_aprobado_el_expediente_pasa_a_revision_y_el_plazo_corre_desde_la_aprobacion()
    {
        var expediente = ExpedienteCon(25.50m);
        var version = expediente.Version;

        var movimiento = expediente.RegistrarPagoAprobado(Aprobado, Horario(), new HashSet<DateOnly>(), 2).Valor;

        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(Aprobado, expediente.InicioPlazoEn);
        Assert.NotNull(expediente.VenceEn);
        Assert.True(expediente.VenceEn > Aprobado);
        Assert.Equal(version + 1, expediente.Version);
        Assert.NotNull(movimiento);
        Assert.Equal(AccionDeMovimiento.PagoAprobado, movimiento!.Accion);
        Assert.Equal(2, movimiento.Secuencia);
        Assert.Null(movimiento.ActorId);
        Assert.Equal(expediente.Id, movimiento.ExpedienteId);
        Assert.Equal(Institucion, movimiento.InstitucionId);
        Assert.Equal(Aprobado, movimiento.OcurridoEn);
    }

    [Fact]
    public void Un_pago_aprobado_de_un_expediente_que_ya_no_espera_pago_no_lo_cambia()
    {
        var expediente = ExpedienteCon(25.50m);
        expediente.RegistrarPagoAprobado(Aprobado, Horario(), new HashSet<DateOnly>(), 2);
        var vence = expediente.VenceEn;
        var version = expediente.Version;

        var movimiento = expediente.RegistrarPagoAprobado(Aprobado.AddHours(1), Horario(), new HashSet<DateOnly>(), 3);

        Assert.True(movimiento.EsExito);
        Assert.Null(movimiento.Valor);
        Assert.Equal(EstadoDeExpediente.EnRevision, expediente.Estado);
        Assert.Equal(vence, expediente.VenceEn);
        Assert.Equal(version, expediente.Version);
    }

    // ---------- evento de la notificación (R-202) ----------

    [Fact]
    public void El_evento_guarda_la_orden_el_request_id_el_resultado_y_la_hora_sin_el_cuerpo()
    {
        var evento = EventoDePago.Registrar(Institucion, "ORD01", "req-1", ResultadoDeEventoDePago.Aplicado, Aprobado);

        Assert.NotEqual(Guid.Empty, evento.Id);
        Assert.Equal(Institucion, evento.InstitucionId);
        Assert.Equal("ORD01", evento.OrdenId);
        Assert.Equal("req-1", evento.XRequestId);
        Assert.Equal(ResultadoDeEventoDePago.Aplicado, evento.Resultado);
        Assert.Equal(Aprobado, evento.RecibidoEn);
    }

    [Theory]
    [InlineData("", "req")]
    [InlineData("ORD", "")]
    public void El_evento_exige_orden_y_request_id(string orden, string requestId)
    {
        Assert.Throws<ArgumentException>(() => EventoDePago.Registrar(Institucion, orden, requestId, ResultadoDeEventoDePago.Aplicado, Aprobado));
    }

    [Fact]
    public void El_evento_no_acepta_un_resultado_desconocido()
    {
        Assert.Throws<ArgumentException>(() => EventoDePago.Registrar(Institucion, "ORD", "req", "otro", Aprobado));
    }

    // ---------- credenciales (FR-223, R-203) ----------

    [Fact]
    public void Las_credenciales_guardan_el_modo_y_los_ultimos_cuatro_caracteres_del_token()
    {
        var actor = Guid.NewGuid();

        var credenciales = CredencialesDePago.Crear(Institucion, ModoDePago.Prueba, "APP_USR-123456-abcd4f2a", "secreto", actor, Aprobado).Valor;

        Assert.Equal(Institucion, credenciales.InstitucionId);
        Assert.Equal(ModoDePago.Prueba, credenciales.Modo);
        Assert.Equal("4f2a", credenciales.TokenFin);
        Assert.Equal("APP_USR-123456-abcd4f2a", credenciales.AccessTokenEnClaro);
        Assert.Equal("secreto", credenciales.WebhookSecretEnClaro);
        Assert.Equal(actor, credenciales.ActualizadoPor);
        Assert.Equal(Aprobado, credenciales.ActualizadoEn);
        Assert.Equal(Aprobado, credenciales.VerificadoEn);
    }

    [Theory]
    [InlineData("", "secreto")]
    [InlineData("   ", "secreto")]
    [InlineData("APP_USR-1234", "")]
    [InlineData("abc", "secreto")]
    public void Credenciales_vacias_o_demasiado_cortas_son_invalidas(string token, string secreto)
    {
        var resultado = CredencialesDePago.Crear(Institucion, ModoDePago.Prueba, token, secreto, Guid.NewGuid(), Aprobado);

        Assert.True(resultado.EsFallo);
        Assert.Equal("credenciales_pago_invalidas", resultado.Error!.Codigo);
    }

    [Fact]
    public void Las_credenciales_solo_son_de_prueba_o_de_produccion()
    {
        var resultado = CredencialesDePago.Crear(Institucion, ModoDePago.Simulado, "APP_USR-1234", "secreto", Guid.NewGuid(), Aprobado);

        Assert.Equal("credenciales_pago_invalidas", resultado.Error!.Codigo);
    }

    [Fact]
    public void El_texto_de_las_credenciales_no_muestra_los_secretos()
    {
        var credenciales = CredencialesDePago.Crear(Institucion, ModoDePago.Prueba, "APP_USR-123456-abcd4f2a", "secreto-xyz", Guid.NewGuid(), Aprobado).Valor;

        var texto = credenciales.ToString();

        Assert.DoesNotContain("APP_USR-123456", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-xyz", texto, StringComparison.Ordinal);
    }
}
