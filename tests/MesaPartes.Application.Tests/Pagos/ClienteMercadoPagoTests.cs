using System.Net;
using System.Text;
using System.Text.Json;
using MesaPartes.Application.Pagos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Pagos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace MesaPartes.Application.Tests.Pagos;

/// <summary>
/// T270 (R-201, R-222; FR-216 a FR-219, FR-223): el cliente real de la API de Orders de Mercado Pago, probado sin red con un
/// manejador HTTP que graba cada solicitud y responde lo que la prueba le indica. Comprueba el cuerpo exacto de la orden (sin
/// moneda, sin URL de notificación y sin datos personales), el token de la institución en cada llamada, la lectura de la orden y
/// de la cuenta, y que todo fallo del proveedor salga como <see cref="PasarelaNoDisponibleException"/> sin mostrar el token.
/// </summary>
public sealed class ClienteMercadoPagoTests
{
    private const string TokenA = "APP_USR-token-de-la-institucion-a";
    private const string TokenB = "APP_USR-token-de-la-institucion-b";
    private const string Retorno = "https://muni.mesadepartesvirtual.win/pago/retorno?expediente=0193a1b2-0000-7000-8000-000000000001";

    private static readonly Guid Clave = Guid.Parse("0193a1b2-0000-7000-8000-0000000000aa");

    private static SolicitudDeOrden Solicitud() => new(
        "p0193a1b200007000800000000000aa", Dinero.Crear(25.50m).Valor, "Licencia de funcionamiento", Clave, Retorno);

    private static CancellationToken Cancelacion => TestContext.Current.CancellationToken;

    // ---- Crear la orden ----

    [Fact]
    public async Task Crear_la_orden_envia_POST_v1_orders_con_el_token_y_la_clave_de_idempotencia()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));
        var cliente = servidor.Cliente();

        await cliente.CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Post, peticion.Metodo);
        Assert.Equal("/v1/orders", peticion.Ruta);
        Assert.Equal("https", peticion.Esquema);
        Assert.EndsWith("mercadopago.com", peticion.Anfitrion, StringComparison.Ordinal);
        Assert.Equal($"Bearer {TokenA}", peticion.Autorizacion);
        Assert.Equal(Clave.ToString("D"), peticion.ClaveDeIdempotencia);
        Assert.Equal("application/json", peticion.TipoDeContenido);
    }

    [Fact]
    public async Task El_cuerpo_de_la_orden_es_online_manual_con_una_partida_y_las_tres_direcciones_de_retorno()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));

        await servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);

        using var cuerpo = JsonDocument.Parse(Assert.Single(servidor.Peticiones).Cuerpo!);
        var raiz = cuerpo.RootElement;
        Assert.Equal("online", raiz.GetProperty("type").GetString());
        Assert.Equal("manual", raiz.GetProperty("processing_mode").GetString());
        Assert.Equal("25.50", raiz.GetProperty("total_amount").GetString());
        Assert.Equal("p0193a1b200007000800000000000aa", raiz.GetProperty("external_reference").GetString());
        Assert.Equal("P1D", raiz.GetProperty("expiration_time").GetString());

        var partida = Assert.Single(raiz.GetProperty("items").EnumerateArray());
        Assert.Equal("Licencia de funcionamiento", partida.GetProperty("title").GetString());
        Assert.Equal("25.50", partida.GetProperty("unit_price").GetString());
        Assert.Equal(1, partida.GetProperty("quantity").GetInt32());

        var online = raiz.GetProperty("config").GetProperty("online");
        Assert.Equal(Retorno, online.GetProperty("success_url").GetString());
        Assert.Equal(Retorno, online.GetProperty("failure_url").GetString());
        Assert.Equal(Retorno, online.GetProperty("pending_url").GetString());
        Assert.Equal("approved", online.GetProperty("auto_return").GetString());
    }

    [Fact]
    public async Task El_cuerpo_de_la_orden_no_lleva_moneda_ni_direccion_de_notificacion_ni_datos_del_pagador()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));

        await servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);

        var texto = Assert.Single(servidor.Peticiones).Cuerpo!;
        Assert.DoesNotContain("currency", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("notification_url", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("payer", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TokenA, texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Crear_la_orden_devuelve_su_identificador_y_la_pagina_de_pago()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));

        var orden = await servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);

        Assert.Equal("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", orden.OrdenId);
        Assert.Equal("https://www.mercadopago.com.pe/checkout/v1/redirect?pref_id=abc", orden.UrlDePago);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Si_Mercado_Pago_no_crea_la_orden_sale_pasarela_no_disponible_sin_el_token(HttpStatusCode estado)
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, """{"errors":[{"code":"algo"}]}"""));

        var error = await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion));

        Assert.DoesNotContain(TokenA, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_orden_creada_sin_pagina_de_pago_sale_pasarela_no_disponible()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, """{"id":"ORD1","status":"created"}"""));

        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion));
    }

    [Fact]
    public async Task Una_respuesta_que_no_es_JSON_sale_pasarela_no_disponible()
    {
        var servidor = new ServidorFalso(_ => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("<html>", Encoding.UTF8, "text/html") });

        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion));
    }

    [Fact]
    public async Task Sin_conexion_o_con_tiempo_agotado_sale_pasarela_no_disponible()
    {
        var sinRed = new ServidorFalso(_ => throw new HttpRequestException("sin conexión"));
        var agotado = new ServidorFalso(_ => throw new TaskCanceledException("tiempo agotado", new TimeoutException()));

        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => sinRed.Cliente().CrearOrdenAsync(TokenA, Solicitud(), Cancelacion));
        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => agotado.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion));
    }

    [Fact]
    public async Task Si_quien_llama_cancela_la_cancelacion_se_respeta()
    {
        using var fuente = new CancellationTokenSource();
        await fuente.CancelAsync();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => servidor.Cliente().CrearOrdenAsync(TokenA, Solicitud(), fuente.Token));
    }

    // ---- El token de la institución en cada llamada ----

    [Fact]
    public async Task Cada_llamada_lleva_el_token_que_recibe_y_ninguno_queda_en_el_cliente()
    {
        var servidor = new ServidorFalso(p => p.Ruta == "/users/me"
            ? ServidorFalso.Json(HttpStatusCode.OK, """{"id":1,"site_id":"MPE"}""")
            : ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));
        var http = servidor.HttpClient();
        var cliente = new ClienteMercadoPago(http);

        await cliente.CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);
        await cliente.VerificarCuentaAsync(TokenB, Cancelacion);
        await cliente.CrearOrdenAsync(TokenA, Solicitud(), Cancelacion);

        Assert.Equal([$"Bearer {TokenA}", $"Bearer {TokenB}", $"Bearer {TokenA}"], servidor.Peticiones.Select(p => p.Autorizacion));
        Assert.Null(http.DefaultRequestHeaders.Authorization);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Sin_token_no_se_llama_a_Mercado_Pago(string token)
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, OrdenCreadaJson));

        await Assert.ThrowsAsync<ArgumentException>(() => servidor.Cliente().CrearOrdenAsync(token, Solicitud(), Cancelacion));
        Assert.Empty(servidor.Peticiones);
    }

    // ---- Consultar la orden ----

    [Fact]
    public async Task Consultar_la_orden_envia_GET_v1_orders_con_el_identificador_y_el_token()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, OrdenProcesadaJson));

        await servidor.Cliente().ConsultarOrdenAsync(TokenB, "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Cancelacion);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Get, peticion.Metodo);
        Assert.Equal("/v1/orders/ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", peticion.Ruta);
        Assert.Equal($"Bearer {TokenB}", peticion.Autorizacion);
    }

    [Fact]
    public async Task El_identificador_de_la_orden_no_puede_cambiar_la_ruta()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.NotFound, "{}"));

        await servidor.Cliente().ConsultarOrdenAsync(TokenA, "../users/me", Cancelacion);

        Assert.StartsWith("/v1/orders/", Assert.Single(servidor.Peticiones).Ruta, StringComparison.Ordinal);
        Assert.DoesNotContain("/users/", Assert.Single(servidor.Peticiones).Ruta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_orden_consultada_trae_estado_referencia_monto_moneda_y_el_pago()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, OrdenProcesadaJson));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Cancelacion);

        Assert.NotNull(orden);
        Assert.Equal("ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", orden.OrdenId);
        Assert.Equal("processed", orden.Status);
        Assert.Equal("accredited", orden.StatusDetail);
        Assert.Equal("p0193a1b200007000800000000000aa", orden.ExternalReference);
        Assert.Equal(25.50m, orden.TotalAmount);
        Assert.Equal("PEN", orden.Currency);
        Assert.Equal("PAY01JQ4S4KY8HWQ6NA5PXB65B3D3", orden.PagoProveedorId);
        Assert.Equal("credit_card", orden.MedioPago);
    }

    [Fact]
    public async Task Con_Yape_el_medio_de_pago_es_yape()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, OrdenProcesadaJson
            .Replace("\"id\":\"visa\",\"type\":\"credit_card\"", "\"id\":\"yape\",\"type\":\"ticket\"", StringComparison.Ordinal)));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Cancelacion);

        Assert.Equal("yape", orden!.MedioPago);
    }

    [Fact]
    public async Task Una_orden_sin_pagos_no_tiene_pago_del_proveedor_ni_medio()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK,
            """{"id":"ORD1","status":"created","status_detail":"created","external_reference":"p1","total_amount":"25.50","currency":"PEN"}"""));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion);

        Assert.NotNull(orden);
        Assert.Equal("created", orden.Status);
        Assert.Null(orden.PagoProveedorId);
        Assert.Null(orden.MedioPago);
    }

    [Fact]
    public async Task Con_varios_intentos_se_toma_el_pago_que_tiene_el_estado_de_la_orden()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, """
            {"id":"ORD1","status":"processed","status_detail":"accredited","external_reference":"p1","total_amount":"25.50","currency":"PEN",
             "transactions":{"payments":[
               {"id":"PAY-RECHAZADO","amount":"25.50","status":"failed","status_detail":"rejected_by_issuer","payment_method":{"id":"master","type":"credit_card"}},
               {"id":"PAY-APROBADO","amount":"25.50","status":"processed","status_detail":"accredited","payment_method":{"id":"debvisa","type":"debit_card"}}]}}
            """));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion);

        Assert.Equal("PAY-APROBADO", orden!.PagoProveedorId);
        Assert.Equal("debit_card", orden.MedioPago);
    }

    [Fact]
    public async Task Un_monto_que_llega_como_numero_tambien_se_lee()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK,
            """{"id":"ORD1","status":"processed","status_detail":"accredited","external_reference":"p1","total_amount":25.5,"currency":"PEN"}"""));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion);

        Assert.Equal(25.50m, orden!.TotalAmount);
    }

    [Fact]
    public async Task Un_monto_ilegible_queda_nulo_y_nunca_coincide()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK,
            """{"id":"ORD1","status":"processed","status_detail":"accredited","external_reference":"p1","total_amount":"veinte","currency":"PEN"}"""));

        var orden = await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion);

        Assert.Null(orden!.TotalAmount);
    }

    [Fact]
    public async Task Una_orden_que_no_existe_para_ese_token_es_nula()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.NotFound, """{"errors":[{"code":"order_not_found"}]}"""));

        Assert.Null(await servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Si_Mercado_Pago_no_responde_la_consulta_sale_pasarela_no_disponible(HttpStatusCode estado)
    {
        // El webhook responde 503 y Mercado Pago reintenta: nunca se aprueba nada sin la consulta.
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, "{}"));

        var error = await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => servidor.Cliente().ConsultarOrdenAsync(TokenA, "ORD1", Cancelacion));

        Assert.DoesNotContain(TokenA, error.ToString(), StringComparison.Ordinal);
    }

    // ---- Verificar la cuenta ----

    [Fact]
    public async Task Verificar_la_cuenta_envia_GET_users_me_y_devuelve_el_site_id()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, """{"id":123,"nickname":"TESTUSER","site_id":"MPE"}"""));

        var cuenta = await servidor.Cliente().VerificarCuentaAsync(TokenA, Cancelacion);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Get, peticion.Metodo);
        Assert.Equal("/users/me", peticion.Ruta);
        Assert.Equal($"Bearer {TokenA}", peticion.Autorizacion);
        Assert.Equal(CuentaDeMercadoPago.Peru, cuenta!.SiteId);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Un_token_que_Mercado_Pago_no_reconoce_devuelve_nulo(HttpStatusCode estado)
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, """{"message":"invalid_token"}"""));

        Assert.Null(await servidor.Cliente().VerificarCuentaAsync(TokenA, Cancelacion));
    }

    [Fact]
    public async Task Si_Mercado_Pago_no_responde_la_verificacion_sale_pasarela_no_disponible()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.InternalServerError, "{}"));

        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => servidor.Cliente().VerificarCuentaAsync(TokenA, Cancelacion));
    }

    [Fact]
    public void El_cliente_real_no_es_simulado()
    {
        Assert.False(new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, "{}")).Cliente().EsSimulada);
    }

    // ---- Registro según MercadoPago:Modo ----

    [Theory]
    [InlineData("Prueba", "Development")]
    [InlineData("Prueba", "Production")]
    [InlineData("Produccion", "Production")]
    [InlineData(null, "Production")]
    public void Los_modos_reales_registran_el_cliente_de_Mercado_Pago(string? modo, string entorno)
    {
        using var proveedor = Registrar(modo, entorno);

        var pasarela = proveedor.GetRequiredService<IPasarelaDePagos>();

        Assert.IsType<ClienteMercadoPago>(pasarela);
        Assert.False(pasarela.EsSimulada);
    }

    [Fact]
    public void El_cliente_registrado_apunta_a_la_API_de_Mercado_Pago_con_8_segundos_de_espera()
    {
        using var proveedor = Registrar("Prueba", "Production");

        var opciones = proveedor.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>()
            .Get($"{ClienteMercadoPago.NombreDelCliente}-standard");

        Assert.Equal(TimeSpan.FromSeconds(8), opciones.TotalRequestTimeout.Timeout);
        Assert.Equal(new Uri(ClienteMercadoPago.DireccionBase), proveedor.GetRequiredService<IHttpClientFactory>()
            .CreateClient(ClienteMercadoPago.NombreDelCliente).BaseAddress);
        Assert.Equal("https", new Uri(ClienteMercadoPago.DireccionBase).Scheme);
    }

    // ---- T458 (enmienda 26, P158, R-229): el cliente registrado no reintenta la creación de la orden ----

    [Fact]
    public async Task El_cliente_registrado_no_reintenta_crear_la_orden_y_envia_la_clave_del_pago_una_sola_vez()
    {
        // Un 503 es justo lo que el manejador estándar reintenta; si el POST se repitiera, Mercado Pago podría crear dos órdenes.
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.ServiceUnavailable, "{}"));
        await using var proveedor = RegistrarConServidor(servidor);

        var pasarela = proveedor.GetRequiredService<IPasarelaDePagos>();
        await Assert.ThrowsAsync<PasarelaNoDisponibleException>(() => pasarela.CrearOrdenAsync(TokenA, Solicitud(), Cancelacion));

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Post, peticion.Metodo);
        Assert.Equal(Clave.ToString("D"), peticion.ClaveDeIdempotencia);
    }

    [Fact]
    public async Task El_cliente_registrado_si_reintenta_la_consulta_de_la_orden()
    {
        // El GET es idempotente: un 503 pasajero se reintenta y la consulta termina bien.
        var llamadas = 0;
        var servidor = new ServidorFalso(_ => Interlocked.Increment(ref llamadas) == 1
            ? ServidorFalso.Json(HttpStatusCode.ServiceUnavailable, "{}")
            : ServidorFalso.Json(HttpStatusCode.OK, OrdenProcesadaJson));
        await using var proveedor = RegistrarConServidor(servidor);

        var orden = await proveedor.GetRequiredService<IPasarelaDePagos>()
            .ConsultarOrdenAsync(TokenA, "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3", Cancelacion);

        Assert.NotNull(orden);
        Assert.Equal(2, servidor.Peticiones.Count);
        Assert.All(servidor.Peticiones, p => Assert.Equal(HttpMethod.Get, p.Metodo));
    }

    /// <summary>
    /// Igual que la API (ServiceDefaults agrega el manejador estándar a todo cliente HTTP), con el servidor falso al final de la
    /// cadena. Solo se acorta la espera entre reintentos para que la prueba no tarde; si hay o no reintento lo decide el registro.
    /// </summary>
    private static ServiceProvider RegistrarConServidor(ServidorFalso servidor)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MercadoPago:Modo"] = "Prueba",
            ["Plataforma:DominioBase"] = "mesadepartesvirtual.win",
        }).Build();
        var servicios = new ServiceCollection().AddLogging();
        servicios.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        servicios.AgregarPagos(configuracion, "Production");
        servicios.AddHttpClient(ClienteMercadoPago.NombreDelCliente).ConfigurePrimaryHttpMessageHandler(() => servidor);
        servicios.PostConfigureAll<HttpStandardResilienceOptions>(opciones => opciones.Retry.Delay = TimeSpan.Zero);
        return servicios.BuildServiceProvider();
    }

    private static ServiceProvider Registrar(string? modo, string entorno)
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MercadoPago:Modo"] = modo,
            ["Plataforma:DominioBase"] = "mesadepartesvirtual.win",
        }).Build();
        // Igual que la API: ServiceDefaults agrega el manejador estándar de resiliencia a todo cliente HTTP.
        var servicios = new ServiceCollection().AddLogging();
        servicios.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        return servicios.AgregarPagos(configuracion, entorno).BuildServiceProvider();
    }

    // ---- Respuestas de ejemplo (forma de la referencia de Orders, R-222; sin datos personales) ----

    private const string OrdenCreadaJson = """
        {"id":"ORD01JQ4S4KY8HWQ6NA5PXB65B3D3","type":"online","processing_mode":"manual","external_reference":"p0193a1b200007000800000000000aa",
         "total_amount":"25.50","currency":"PEN","status":"created","status_detail":"created","expiration_time":"P1D",
         "checkout_url":"https://www.mercadopago.com.pe/checkout/v1/redirect?pref_id=abc"}
        """;

    private const string OrdenProcesadaJson = """
        {"id":"ORD01JQ4S4KY8HWQ6NA5PXB65B3D3","type":"online","processing_mode":"manual","external_reference":"p0193a1b200007000800000000000aa",
         "total_amount":"25.50","total_paid_amount":"25.50","currency":"PEN","status":"processed","status_detail":"accredited",
         "transactions":{"payments":[{"id":"PAY01JQ4S4KY8HWQ6NA5PXB65B3D3","amount":"25.50","status":"processed","status_detail":"accredited",
           "payment_method":{"id":"visa","type":"credit_card"}}],"refunds":[]}}
        """;

    /// <summary>Servidor de Mercado Pago en memoria: graba cada solicitud (con su cuerpo) y responde con la función dada.</summary>
    private sealed class ServidorFalso(Func<PeticionGrabada, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<PeticionGrabada> Peticiones { get; } = [];

        public static HttpResponseMessage Json(HttpStatusCode estado, string json)
            => new(estado) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public HttpClient HttpClient() => new(this) { BaseAddress = new Uri(ClienteMercadoPago.DireccionBase) };

        public ClienteMercadoPago Cliente() => new(HttpClient());

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var peticion = new PeticionGrabada(
                request.Method,
                request.RequestUri!.Scheme,
                request.RequestUri.Host,
                request.RequestUri.AbsolutePath,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Idempotency-Key", out var claves) ? claves.Single() : null,
                request.Content?.Headers.ContentType?.MediaType,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            Peticiones.Add(peticion);
            return responder(peticion);
        }
    }

    private sealed record PeticionGrabada(
        HttpMethod Metodo, string Esquema, string Anfitrion, string Ruta, string? Autorizacion, string? ClaveDeIdempotencia,
        string? TipoDeContenido, string? Cuerpo);
}
