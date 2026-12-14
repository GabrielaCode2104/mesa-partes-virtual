using System.Net;
using System.Text;
using System.Text.Json;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Mensajeria.Falsos;
using MesaPartes.Infrastructure.Mensajeria.Resend;
using MesaPartes.Infrastructure.Mensajeria.Twilio;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MesaPartes.Application.Tests.Mensajeria;

/// <summary>
/// T102 (enmienda 25 del módulo 2, P157, R-228; FR-009, FR-013, FR-035, FR-249): los adaptadores reales de correo (Resend) y de
/// SMS (Twilio), probados sin red con un manejador HTTP que graba cada solicitud y responde lo que la prueba indica. Comprueba la
/// solicitud exacta a cada proveedor, el celular en E.164 de Perú, que todo fallo salga como <see cref="EnvioNoAceptadoException"/>
/// sin claves ni datos personales (para que la bandeja de salida reintente), que el cliente no reintente por su cuenta, que no
/// escriba registros con datos y la selección por entorno con falla cerrada.
/// </summary>
public sealed class AdaptadoresRealesTests
{
    // Valores de prueba con la forma de los reales; ninguno es una credencial verdadera.
    private const string ClaveResend = "re_clave_de_prueba_123456";
    private const string Remitente = "Mesa de Partes Virtual <no-responder@correo.mesadepartesvirtual.win>";
    private const string CuentaSid = "AC00000000000000000000000000000001";
    private const string ClaveDeApiSid = "SK00000000000000000000000000000002";
    private const string SecretoDeApi = "secreto-de-la-clave-de-api-de-prueba";
    private const string ServicioSid = "MG00000000000000000000000000000003";
    private const string NumeroRemitente = "+15005550006"; // Número mágico de pruebas de Twilio, no es una línea real.

    private const string Correo = "persona.prueba@ejemplo.pe";
    private const string Celular = "987654321";
    private const string Codigo = "482913";

    private static CancellationToken Cancelacion => TestContext.Current.CancellationToken;

    private static MensajeDeCorreo UnCorreo() => new(Correo, "Su código de verificación", $"Su código es {Codigo}.");

    private static MensajeDeSms UnSms(string celular = Celular) => new(celular, $"Mesa de Partes: su código es {Codigo}.");

    // ---------- Correo con Resend ----------

    [Fact]
    public async Task El_correo_se_envia_con_POST_emails_a_Resend_con_la_clave_y_el_remitente()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, """{"id":"49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"}"""));

        await servidor.Resend().EnviarAsync(UnCorreo(), Cancelacion);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Post, peticion.Metodo);
        Assert.Equal("https://api.resend.com/emails", peticion.Url);
        Assert.Equal($"Bearer {ClaveResend}", peticion.Autorizacion);
        Assert.Equal("application/json", peticion.TipoDeContenido);

        using var cuerpo = JsonDocument.Parse(peticion.Cuerpo!);
        var raiz = cuerpo.RootElement;
        Assert.Equal(Remitente, raiz.GetProperty("from").GetString());
        Assert.Equal([Correo], raiz.GetProperty("to").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal("Su código de verificación", raiz.GetProperty("subject").GetString());
        Assert.Equal($"Su código es {Codigo}.", raiz.GetProperty("text").GetString());
        Assert.Equal(4, raiz.EnumerateObject().Count());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Si_Resend_no_acepta_el_correo_falla_sin_mostrar_la_clave_ni_los_datos(HttpStatusCode estado)
    {
        // El proveedor puede repetir el destinatario en su respuesta: el error no debe llevarlo.
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, $$"""{"name":"validation_error","message":"{{Correo}} {{ClaveResend}}"}"""));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Resend().EnviarAsync(UnCorreo(), Cancelacion));

        Assert.Contains("Resend", error.Message, StringComparison.Ordinal);
        Assert.Contains(((int)estado).ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message, StringComparison.Ordinal);
        AfirmarSinSecretosNiDatos(error.ToString());
    }

    [Fact]
    public async Task Si_Resend_no_responde_falla_sin_mostrar_los_datos()
    {
        var servidor = new ServidorFalso(_ => throw new HttpRequestException($"No se pudo conectar para {Correo}"));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Resend().EnviarAsync(UnCorreo(), Cancelacion));

        Assert.Contains(nameof(HttpRequestException), error.Message, StringComparison.Ordinal);
        AfirmarSinSecretosNiDatos(error.ToString());
    }

    [Fact]
    public async Task Un_tiempo_agotado_es_un_fallo_del_envio_y_no_una_cancelacion()
    {
        // Si saliera como OperationCanceledException, el trabajo de envío no contaría el intento ni reintentaría con su retroceso.
        var servidor = new ServidorFalso(_ => throw new TaskCanceledException("tiempo agotado", new TimeoutException()));

        await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Resend().EnviarAsync(UnCorreo(), Cancelacion));
    }

    [Fact]
    public async Task La_cancelacion_del_llamador_se_respeta()
    {
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => servidor.Resend().EnviarAsync(UnCorreo(), cancelado.Token));
    }

    // ---------- SMS con Twilio ----------

    [Fact]
    public async Task El_SMS_se_envia_con_POST_Messages_a_Twilio_con_la_clave_de_API_y_el_servicio_de_mensajeria()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, """{"sid":"SM0000","status":"accepted"}"""));

        await servidor.Twilio().EnviarAsync(UnSms(), Cancelacion);

        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal(HttpMethod.Post, peticion.Metodo);
        Assert.Equal($"https://api.twilio.com/2010-04-01/Accounts/{CuentaSid}/Messages.json", peticion.Url);
        var basica = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClaveDeApiSid}:{SecretoDeApi}"));
        Assert.Equal($"Basic {basica}", peticion.Autorizacion);
        Assert.Equal("application/x-www-form-urlencoded", peticion.TipoDeContenido);

        var formulario = Formulario(peticion.Cuerpo!);
        Assert.Equal("+51987654321", formulario["To"]);
        Assert.Equal(ServicioSid, formulario["MessagingServiceSid"]);
        Assert.Equal($"Mesa de Partes: su código es {Codigo}.", formulario["Body"]);
        Assert.Equal(3, formulario.Count);
    }

    [Fact]
    public async Task Con_numero_remitente_el_SMS_sale_con_From_y_sin_servicio_de_mensajeria()
    {
        // T460 (R-229): la cuenta de prueba de Twilio no permite Messaging Services; el SMS sale del número de Twilio.
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, """{"sid":"SM0000","status":"queued"}"""));

        await servidor.Twilio(new OpcionesDeTwilio(CuentaSid, ClaveDeApiSid, SecretoDeApi, null, NumeroRemitente)).EnviarAsync(UnSms(), Cancelacion);

        var formulario = Formulario(Assert.Single(servidor.Peticiones).Cuerpo!);
        Assert.Equal("+51987654321", formulario["To"]);
        Assert.Equal(NumeroRemitente, formulario["From"]);
        Assert.False(formulario.ContainsKey("MessagingServiceSid"));
        Assert.Equal(3, formulario.Count);
    }

    [Theory]
    [InlineData("987654321", "+51987654321")]
    [InlineData("912345678", "+51912345678")]
    [InlineData("+51987654321", "+51987654321")]
    public void El_celular_se_envia_en_E164_de_Peru(string celular, string esperado)
        => Assert.Equal(esperado, EnviadorDeSmsTwilio.NumeroE164(celular));

    [Theory]
    [InlineData("87654321")]
    [InlineData("887654321")]
    [InlineData("51987654321")]
    [InlineData("+5198765432")]
    [InlineData("+15551234567")]
    [InlineData("987 654 321")]
    [InlineData("")]
    public async Task Un_celular_que_no_es_peruano_falla_sin_llamar_a_Twilio_y_sin_mostrar_el_numero(string celular)
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, "{}"));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Twilio().EnviarAsync(UnSms(celular), Cancelacion));

        Assert.Empty(servidor.Peticiones);
        if (celular.Length > 0)
        {
            Assert.DoesNotContain(celular, error.ToString(), StringComparison.Ordinal);
        }

        AfirmarSinSecretosNiDatos(error.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Si_Twilio_no_acepta_el_SMS_falla_sin_mostrar_las_claves_ni_los_datos(HttpStatusCode estado)
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, $$"""{"code":21211,"message":"The 'To' number +51{{Celular}} is not valid"}"""));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Twilio().EnviarAsync(UnSms(), Cancelacion));

        Assert.Contains("Twilio", error.Message, StringComparison.Ordinal);
        Assert.Contains(((int)estado).ToString(System.Globalization.CultureInfo.InvariantCulture), error.Message, StringComparison.Ordinal);
        AfirmarSinSecretosNiDatos(error.ToString());
    }

    [Fact]
    public async Task Si_Twilio_no_responde_falla_sin_mostrar_los_datos()
    {
        var servidor = new ServidorFalso(_ => throw new HttpRequestException($"Fallo de red al enviar a {Celular}"));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Twilio().EnviarAsync(UnSms(), Cancelacion));

        AfirmarSinSecretosNiDatos(error.ToString());
    }

    // ---------- Causa del rechazo de Twilio (enmienda 29): solo el código numérico y el estado HTTP ----------

    private const string CuerpoDeErrorDeTwilio =
        """{"code":21608,"message":"The number +51987654321 is unverified. Trial accounts cannot send messages to unverified numbers","more_info":"https://www.twilio.com/docs/errors/21608","status":400}""";

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Si_Twilio_rechaza_el_SMS_se_registra_solo_el_codigo_de_error_y_el_estado_HTTP(HttpStatusCode estado)
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, CuerpoDeErrorDeTwilio));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(
            () => servidor.Twilio(registro: registro).EnviarAsync(UnSms(), Cancelacion));

        var todo = string.Join('\n', registro.Lineas);
        var codigoHttp = ((int)estado).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains($"Estado={codigoHttp}", todo, StringComparison.Ordinal);
        Assert.Contains("CodigoDeTwilio=21608", todo, StringComparison.Ordinal);
        Assert.Contains("21608", error.Message, StringComparison.Ordinal);
        Assert.Contains(codigoHttp, error.Message, StringComparison.Ordinal);
        AfirmarSoloElCodigoYElEstado(todo);
        AfirmarSoloElCodigoYElEstado(error.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Bad Gateway +51987654321</body></html>")]
    [InlineData("""{"message":"The number +51987654321 is unverified"}""")]
    [InlineData("""{"code":"21608","message":"+51987654321"}""")]
    [InlineData("""{"code":21608.5,"message":"+51987654321"}""")]
    [InlineData("""{"code":-5,"message":"+51987654321"}""")]
    [InlineData("""{"code":99999999999,"message":"+51987654321"}""")]
    [InlineData("""{"code":null}""")]
    [InlineData("""[21608]""")]
    public async Task Si_el_cuerpo_de_Twilio_no_trae_un_codigo_numerico_valido_se_registra_solo_el_estado(string cuerpo)
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.BadRequest, cuerpo));

        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(
            () => servidor.Twilio(registro: registro).EnviarAsync(UnSms(), Cancelacion));

        var todo = string.Join('\n', registro.Lineas);
        Assert.Contains("Estado=400", todo, StringComparison.Ordinal);
        Assert.DoesNotContain("CodigoDeTwilio=21608", todo, StringComparison.Ordinal);
        Assert.Contains("HTTP 400", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("21608", error.Message, StringComparison.Ordinal);
        AfirmarSoloElCodigoYElEstado(todo);
        AfirmarSoloElCodigoYElEstado(error.ToString());
    }

    [Fact]
    public async Task Un_cuerpo_de_error_enorme_se_lee_con_tope_y_no_se_registra()
    {
        var registro = new RegistroEnMemoria();
        var enorme = "{\"code\":21211,\"message\":\"" + new string('x', 5_000_000) + "\"}";
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.BadRequest, enorme));

        await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Twilio(registro: registro).EnviarAsync(UnSms(), Cancelacion));

        var todo = string.Join('\n', registro.Lineas);
        Assert.DoesNotContain("xxxxxxxxxx", todo, StringComparison.Ordinal);
        Assert.True(todo.Length < 2_000, $"El registro es demasiado largo ({todo.Length} caracteres).");
    }

    [Fact]
    public async Task Un_SMS_aceptado_no_registra_ningun_rechazo()
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, """{"sid":"SM0000","status":"queued"}"""));

        await servidor.Twilio(registro: registro).EnviarAsync(UnSms(), Cancelacion);

        Assert.Empty(registro.Lineas);
    }

    [Fact]
    public async Task Si_Twilio_no_responde_no_se_inventa_un_codigo_de_twilio()
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(_ => throw new HttpRequestException($"Fallo de red al enviar a {Celular}"));

        await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => servidor.Twilio(registro: registro).EnviarAsync(UnSms(), Cancelacion));

        Assert.DoesNotContain("CodigoDeTwilio", string.Join('\n', registro.Lineas), StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_cliente_registrado_registra_el_codigo_de_error_de_Twilio_con_el_estado_y_nada_mas()
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(p => p.Url.Contains("twilio", StringComparison.Ordinal)
            ? ServidorFalso.Json(HttpStatusCode.BadRequest, CuerpoDeErrorDeTwilio)
            : ServidorFalso.Json(HttpStatusCode.OK, "{}"));
        await using var proveedor = RegistrarConServidor(servidor, registro);

        using var alcance = proveedor.CreateScope();
        await Assert.ThrowsAsync<EnvioNoAceptadoException>(
            () => alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>().EnviarAsync(UnSms(), Cancelacion));

        var lineaDelAdaptador = Assert.Single(registro.Lineas, l => l.Contains("CodigoDeTwilio=21608", StringComparison.Ordinal));
        Assert.Contains("Estado=400", lineaDelAdaptador, StringComparison.Ordinal);
        AfirmarSoloElCodigoYElEstado(lineaDelAdaptador);
    }

    // ---------- Reintentos: el manejador "Twilio-standard" es el propio del cliente y nunca reenvía un POST ----------

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task El_cliente_registrado_de_Twilio_envia_el_POST_una_sola_vez_con_cualquier_estado(HttpStatusCode estado)
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(estado, CuerpoDeErrorDeTwilio));
        await using var proveedor = RegistrarConServidor(servidor, registro);

        using var alcance = proveedor.CreateScope();
        await Assert.ThrowsAsync<EnvioNoAceptadoException>(
            () => alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>().EnviarAsync(UnSms(), Cancelacion));

        Assert.Single(servidor.Peticiones);
        // Polly deja una línea («Execution attempt») por cada intento evaluado de cada manejador de reintentos de la cadena. Una sola
        // línea, la del intento 0 y sin manejarse, significa un solo manejador (el propio, no el de ServiceDefaults) y ningún reenvío.
        var intento = Assert.Single(registro.Lineas, l => l.Contains("Twilio-standard//Standard-Retry", StringComparison.Ordinal));
        Assert.Contains("Attempt: '0'", intento, StringComparison.Ordinal);
        Assert.Contains("Handled: 'False'", intento, StringComparison.Ordinal);
    }

    private static void AfirmarSoloElCodigoYElEstado(string texto)
    {
        foreach (var prohibido in new[]
        {
            Celular, "51987654321", "unverified", "Trial accounts", "more_info", "twilio.com/docs", CuentaSid, ClaveDeApiSid, SecretoDeApi,
            Codigo,
        })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.Ordinal);
        }
    }

    // ---------- Clientes registrados: sin reintentos propios y sin registros con datos ----------

    [Fact]
    public async Task El_cliente_registrado_no_reintenta_el_POST_porque_el_reintento_es_de_la_bandeja_de_salida()
    {
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.InternalServerError, "{}"));
        await using var proveedor = RegistrarConServidor(servidor, new RegistroEnMemoria());

        using var alcance = proveedor.CreateScope();
        var correo = alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>();
        var sms = alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>();

        await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => correo.EnviarAsync(UnCorreo(), Cancelacion));
        await Assert.ThrowsAsync<EnvioNoAceptadoException>(() => sms.EnviarAsync(UnSms(), Cancelacion));

        Assert.Equal(2, servidor.Peticiones.Count);
    }

    [Fact]
    public async Task Los_clientes_registrados_no_escriben_claves_ni_datos_personales_en_los_registros()
    {
        var registro = new RegistroEnMemoria();
        var servidor = new ServidorFalso(p => p.Url.Contains("twilio", StringComparison.Ordinal)
            ? ServidorFalso.Json(HttpStatusCode.Created, "{}")
            : ServidorFalso.Json(HttpStatusCode.OK, "{}"));
        await using var proveedor = RegistrarConServidor(servidor, registro);

        using var alcance = proveedor.CreateScope();
        await alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>().EnviarAsync(UnCorreo(), Cancelacion);
        await alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>().EnviarAsync(UnSms(), Cancelacion);

        Assert.Equal(2, servidor.Peticiones.Count);
        var todo = string.Join('\n', registro.Lineas);
        AfirmarSinSecretosNiDatos(todo);
        Assert.DoesNotContain(CuentaSid, todo, StringComparison.Ordinal);
    }

    [Fact]
    public void Los_clientes_registrados_esperan_10_segundos_como_maximo()
    {
        using var proveedor = Registrar(ConfiguracionCompleta());
        var opciones = proveedor.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>();

        foreach (var nombre in new[] { EnviadorDeCorreoResend.NombreDelCliente, EnviadorDeSmsTwilio.NombreDelCliente })
        {
            var deEste = opciones.Get($"{nombre}-standard");
            Assert.Equal(TimeSpan.FromSeconds(10), deEste.TotalRequestTimeout.Timeout);
            Assert.Equal(TimeSpan.FromSeconds(10), deEste.AttemptTimeout.Timeout);
        }
    }

    // ---------- Selección por entorno y falla cerrada ----------

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Development", "false")]
    [InlineData("Testing", null)]
    [InlineData("Testing", "true")]
    public void En_Development_y_Testing_se_usan_los_adaptadores_falsos(string entorno, string? indicador)
        => Assert.True(EnviadoresReales.UsaAdaptadoresFalsos(Configuracion(("Mensajeria:UsarAdaptadoresFalsos", indicador)), entorno));

    [Theory]
    [InlineData("Production", null)]
    [InlineData("Production", "false")]
    [InlineData("Staging", null)]
    public void Fuera_de_Development_y_Testing_se_usan_los_proveedores_reales(string entorno, string? indicador)
        => Assert.False(EnviadoresReales.UsaAdaptadoresFalsos(Configuracion(("Mensajeria:UsarAdaptadoresFalsos", indicador)), entorno));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Fuera_de_Development_y_Testing_los_adaptadores_falsos_detienen_el_arranque(string entorno)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => EnviadoresReales.UsaAdaptadoresFalsos(Configuracion(("Mensajeria:UsarAdaptadoresFalsos", "true")), entorno));

        Assert.Contains("Mensajeria:UsarAdaptadoresFalsos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Con_la_configuracion_completa_se_registran_Resend_y_Twilio()
    {
        using var proveedor = Registrar(ConfiguracionCompleta());
        using var alcance = proveedor.CreateScope();

        Assert.IsType<EnviadorDeCorreoResend>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>());
        Assert.IsType<EnviadorDeSmsTwilio>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
    }

    [Theory]
    [InlineData("Mensajeria:Correo:Remitente")]
    [InlineData("Mensajeria:Correo:Resend:ClaveDeApi")]
    [InlineData("Mensajeria:Sms:Twilio:CuentaSid")]
    [InlineData("Mensajeria:Sms:Twilio:ClaveDeApiSid")]
    [InlineData("Mensajeria:Sms:Twilio:SecretoDeApi")]
    [InlineData("Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid")]
    [InlineData("Plataforma:DominioBase")]
    public void Sin_una_configuracion_la_API_no_arranca_y_el_mensaje_la_nombra_sin_mostrar_valores(string falta)
    {
        var valores = ConfiguracionCompleta();
        valores[falta] = " ";

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(falta, error.Message, StringComparison.Ordinal);
        AfirmarSinSecretosNiDatos(error.Message);
    }

    [Theory]
    [InlineData("Mensajeria:Sms:Twilio:CuentaSid", "SK00000000000000000000000000000009")]
    [InlineData("Mensajeria:Sms:Twilio:ClaveDeApiSid", "AC00000000000000000000000000000009")]
    [InlineData("Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid", "PN00000000000000000000000000000009")]
    public void Un_identificador_de_Twilio_con_otro_prefijo_detiene_el_arranque_sin_mostrar_su_valor(string clave, string valor)
    {
        var valores = ConfiguracionCompleta();
        valores[clave] = valor;

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(clave, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(valor, error.Message, StringComparison.Ordinal);
    }

    // ---------- T460 (R-229): número remitente o Messaging Service, exactamente uno ----------

    [Fact]
    public async Task Con_el_numero_remitente_configurado_en_lugar_del_servicio_el_cliente_registrado_envia_From()
    {
        var valores = ConfiguracionCompleta();
        valores.Remove(EnviadoresReales.ClaveServicioDeMensajeriaSid);
        valores[EnviadoresReales.ClaveNumeroRemitente] = NumeroRemitente;
        var servidor = new ServidorFalso(_ => ServidorFalso.Json(HttpStatusCode.Created, "{}"));
        await using var proveedor = RegistrarConServidor(servidor, new RegistroEnMemoria(), valores);

        using var alcance = proveedor.CreateScope();
        await alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>().EnviarAsync(UnSms(), Cancelacion);

        var formulario = Formulario(Assert.Single(servidor.Peticiones).Cuerpo!);
        Assert.Equal(NumeroRemitente, formulario["From"]);
        Assert.False(formulario.ContainsKey("MessagingServiceSid"));
    }

    [Fact]
    public void Sin_numero_remitente_ni_servicio_de_mensajeria_la_API_no_arranca_y_nombra_las_dos_configuraciones()
    {
        var valores = ConfiguracionCompleta();
        valores.Remove(EnviadoresReales.ClaveServicioDeMensajeriaSid);

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(EnviadoresReales.ClaveServicioDeMensajeriaSid, error.Message, StringComparison.Ordinal);
        Assert.Contains(EnviadoresReales.ClaveNumeroRemitente, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Con_numero_remitente_y_servicio_de_mensajeria_a_la_vez_la_API_no_arranca_sin_mostrar_sus_valores()
    {
        var valores = ConfiguracionCompleta();
        valores[EnviadoresReales.ClaveNumeroRemitente] = NumeroRemitente;

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(EnviadoresReales.ClaveServicioDeMensajeriaSid, error.Message, StringComparison.Ordinal);
        Assert.Contains(EnviadoresReales.ClaveNumeroRemitente, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ServicioSid, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(NumeroRemitente, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("15005550006")]
    [InlineData("+1 500 555 0006")]
    [InlineData("+0123456789")]
    [InlineData("+1234567")]
    [InlineData("+1234567890123456")]
    [InlineData("MG00000000000000000000000000000003")]
    public void Un_numero_remitente_que_no_esta_en_E164_detiene_el_arranque_sin_mostrarlo(string numero)
    {
        var valores = ConfiguracionCompleta();
        valores.Remove(EnviadoresReales.ClaveServicioDeMensajeriaSid);
        valores[EnviadoresReales.ClaveNumeroRemitente] = numero;

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(EnviadoresReales.ClaveNumeroRemitente, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(numero, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Mesa de Partes <no-responder@otro-dominio.com>")]
    [InlineData("no-responder@mesadepartesvirtual.win.otro.com")]
    [InlineData("no-responder@otromesadepartesvirtual.win")]
    [InlineData("no-responder@correo.otromesadepartesvirtual.win")]
    [InlineData("no es una dirección")]
    public void Un_remitente_fuera_del_dominio_de_la_plataforma_detiene_el_arranque(string remitente)
    {
        var valores = ConfiguracionCompleta();
        valores["Mensajeria:Correo:Remitente"] = remitente;

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains("Mensajeria:Correo:Remitente", error.Message, StringComparison.Ordinal);
        Assert.Contains("mesadepartesvirtual.win", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no-responder@mesadepartesvirtual.win")]
    [InlineData("Mesa de Partes Virtual <No-Responder@MesaDePartesVirtual.win>")]
    [InlineData("no-responder@correo.mesadepartesvirtual.win")] // T459: subdominio de envío verificado en Resend (R-229)
    [InlineData("Mesa de Partes Virtual <no-responder@Correo.MesaDePartesVirtual.win>")]
    public void Un_remitente_del_dominio_de_la_plataforma_se_acepta(string remitente)
    {
        var valores = ConfiguracionCompleta();
        valores["Mensajeria:Correo:Remitente"] = remitente;

        using var proveedor = Registrar(valores);

        Assert.NotNull(proveedor.GetRequiredService<IEnviadorDeCorreo>());
    }

    // ---------- Composición de Infrastructure ----------

    [Fact]
    public void En_Production_la_composicion_registra_los_proveedores_reales_y_no_el_buzon_de_desarrollo()
    {
        var servicios = new ServiceCollection().AddLogging()
            .AgregarInfraestructura(Configuracion(ConfiguracionDeProduccion()), esDesarrollo: false, "Production");

        using var proveedor = servicios.BuildServiceProvider();
        using var alcance = proveedor.CreateScope();
        Assert.IsType<EnviadorDeCorreoResend>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>());
        Assert.IsType<EnviadorDeSmsTwilio>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
        Assert.DoesNotContain(servicios, d => d.ServiceType == typeof(BuzonDeMensajesFalsos));
    }

    [Fact]
    public void En_Production_sin_la_clave_de_Resend_la_composicion_no_arranca()
    {
        var valores = ConfiguracionDeProduccion();
        valores.Remove("Mensajeria:Correo:Resend:ClaveDeApi");

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, "Production"));

        Assert.Contains("Mensajeria:Correo:Resend:ClaveDeApi", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_Production_con_los_adaptadores_falsos_la_composicion_no_arranca()
    {
        var valores = ConfiguracionDeProduccion();
        valores["Mensajeria:UsarAdaptadoresFalsos"] = "true";

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, "Production"));

        Assert.Contains("Mensajeria:UsarAdaptadoresFalsos", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void En_Testing_la_composicion_usa_los_adaptadores_falsos_sin_pedir_proveedores()
    {
        var valores = ConfiguracionDeProduccion();
        foreach (var clave in ConfiguracionCompleta().Keys.Where(c => c.StartsWith("Mensajeria:", StringComparison.Ordinal)))
        {
            valores.Remove(clave);
        }

        var servicios = new ServiceCollection().AddLogging()
            .AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, "Testing");

        using var proveedor = servicios.BuildServiceProvider();
        using var alcance = proveedor.CreateScope();
        Assert.IsType<EnviadorDeCorreoFalso>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>());
        Assert.IsType<EnviadorDeSmsFalso>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
    }

    // ---------- T470 (enmienda 30, R-232): canal SMS configurable ----------

    private static readonly string[] VariablesDeTwilio =
    [
        EnviadoresReales.ClaveCuentaSid, EnviadoresReales.ClaveClaveDeApiSid, EnviadoresReales.ClaveSecretoDeApi,
        EnviadoresReales.ClaveServicioDeMensajeriaSid, EnviadoresReales.ClaveNumeroRemitente,
    ];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Apagado")]
    [InlineData("apagado")]
    [InlineData("APAGADO")]
    public void Sin_canal_o_con_el_canal_apagado_el_SMS_esta_apagado(string? valor)
        => Assert.False(EnviadoresReales.LeerCanalSms(Configuracion((EnviadoresReales.ClaveCanalSms, valor))).SmsEncendido);

    [Theory]
    [InlineData("Encendido")]
    [InlineData("encendido")]
    [InlineData(" ENCENDIDO ")]
    public void Con_el_canal_encendido_el_SMS_esta_encendido(string valor)
        => Assert.True(EnviadoresReales.LeerCanalSms(Configuracion((EnviadoresReales.ClaveCanalSms, valor))).SmsEncendido);

    [Theory]
    [InlineData("true")]
    [InlineData("Si")]
    [InlineData("Twilio-secreto-9")]
    public void Otro_valor_del_canal_detiene_el_arranque_nombrando_la_configuracion_y_los_dos_valores_sin_mostrar_el_leido(string valor)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => EnviadoresReales.LeerCanalSms(Configuracion((EnviadoresReales.ClaveCanalSms, valor))));

        Assert.Contains(EnviadoresReales.ClaveCanalSms, error.Message, StringComparison.Ordinal);
        Assert.Contains("Encendido", error.Message, StringComparison.Ordinal);
        Assert.Contains("Apagado", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(valor, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Con_el_canal_apagado_los_enviadores_reales_no_piden_Twilio_y_el_SMS_es_el_del_canal_apagado()
    {
        var valores = ConfiguracionCompleta();
        valores[EnviadoresReales.ClaveCanalSms] = "Apagado";
        foreach (var clave in VariablesDeTwilio)
        {
            valores.Remove(clave);
        }

        using var proveedor = Registrar(valores);
        using var alcance = proveedor.CreateScope();

        Assert.IsType<EnviadorDeCorreoResend>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>());
        Assert.IsType<EnviadorDeSmsApagado>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
    }

    [Fact]
    public void Con_el_canal_apagado_una_variable_de_Twilio_mal_escrita_no_detiene_el_arranque_porque_no_se_lee()
    {
        var valores = ConfiguracionCompleta();
        valores[EnviadoresReales.ClaveCanalSms] = "Apagado";
        valores[EnviadoresReales.ClaveCuentaSid] = "SK-no-es-una-cuenta";
        valores[EnviadoresReales.ClaveNumeroRemitente] = NumeroRemitente; // los dos remitentes a la vez tampoco importan

        using var proveedor = Registrar(valores);
        using var alcance = proveedor.CreateScope();

        Assert.IsType<EnviadorDeSmsApagado>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
    }

    [Fact]
    public void Con_el_canal_encendido_sin_Twilio_la_API_no_arranca_como_hasta_ahora()
    {
        var valores = ConfiguracionCompleta();
        valores.Remove(EnviadoresReales.ClaveSecretoDeApi);

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AgregarEnviadoresReales(Configuracion(valores)));

        Assert.Contains(EnviadoresReales.ClaveSecretoDeApi, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_enviador_del_canal_apagado_falla_sin_llamar_a_nadie_y_sin_el_destinatario_ni_el_texto()
    {
        var error = await Assert.ThrowsAsync<EnvioNoAceptadoException>(
            () => new EnviadorDeSmsApagado().EnviarAsync(UnSms(), Cancelacion));

        Assert.Contains("canal SMS está apagado", error.Message, StringComparison.Ordinal);
        Assert.Null(error.EstadoHttp);
        AfirmarSinSecretosNiDatos(error.Message);
    }

    [Fact]
    public void En_Production_con_el_canal_apagado_la_composicion_arranca_sin_ninguna_variable_de_Twilio()
    {
        var valores = ConfiguracionDeProduccion();
        valores.Remove(EnviadoresReales.ClaveCanalSms);
        foreach (var clave in VariablesDeTwilio)
        {
            valores.Remove(clave);
        }

        var servicios = new ServiceCollection().AddLogging()
            .AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, "Production");

        using var proveedor = servicios.BuildServiceProvider();
        using var alcance = proveedor.CreateScope();
        Assert.IsType<EnviadorDeCorreoResend>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeCorreo>());
        Assert.IsType<EnviadorDeSmsApagado>(alcance.ServiceProvider.GetRequiredService<IEnviadorDeSms>());
        Assert.False(proveedor.GetRequiredService<OpcionesDeMensajeria>().SmsEncendido);
    }

    [Theory]
    [InlineData("Production", "Encendido", true)]
    [InlineData("Testing", "Encendido", true)]
    [InlineData("Testing", null, false)]
    public void La_composicion_entrega_a_los_casos_de_uso_el_estado_del_canal(string entorno, string? canal, bool encendido)
    {
        var valores = ConfiguracionDeProduccion();
        valores[EnviadoresReales.ClaveCanalSms] = canal;

        using var proveedor = new ServiceCollection().AddLogging()
            .AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, entorno).BuildServiceProvider();

        Assert.Equal(encendido, proveedor.GetRequiredService<OpcionesDeMensajeria>().SmsEncendido);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Testing")]
    public void Un_canal_invalido_detiene_la_composicion_en_cualquier_entorno(string entorno)
    {
        var valores = ConfiguracionDeProduccion();
        valores[EnviadoresReales.ClaveCanalSms] = "quizas";

        var error = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AgregarInfraestructura(Configuracion(valores), esDesarrollo: false, entorno));

        Assert.Contains(EnviadoresReales.ClaveCanalSms, error.Message, StringComparison.Ordinal);
    }

    // ---------- Apoyo ----------

    private static void AfirmarSinSecretosNiDatos(string texto)
    {
        foreach (var prohibido in new[] { ClaveResend, SecretoDeApi, Correo, Celular, Codigo })
        {
            Assert.DoesNotContain(prohibido, texto, StringComparison.Ordinal);
        }
    }

    /// <summary>Configuración completa con el canal SMS encendido (enmienda 30): así se exige y se registra Twilio.</summary>
    private static Dictionary<string, string?> ConfiguracionCompleta() => new()
    {
        [EnviadoresReales.ClaveCanalSms] = "Encendido",
        ["Plataforma:DominioBase"] = "mesadepartesvirtual.win",
        ["Mensajeria:Correo:Remitente"] = Remitente,
        ["Mensajeria:Correo:Resend:ClaveDeApi"] = ClaveResend,
        ["Mensajeria:Sms:Twilio:CuentaSid"] = CuentaSid,
        ["Mensajeria:Sms:Twilio:ClaveDeApiSid"] = ClaveDeApiSid,
        ["Mensajeria:Sms:Twilio:SecretoDeApi"] = SecretoDeApi,
        ["Mensajeria:Sms:Twilio:ServicioDeMensajeriaSid"] = ServicioSid,
    };

    /// <summary>Lo mínimo para que la composición de Infrastructure arranque en Production (sin conectarse a nada).</summary>
    private static Dictionary<string, string?> ConfiguracionDeProduccion()
    {
        var valores = ConfiguracionCompleta();
        valores["ConnectionStrings:Aplicacion"] = "Host=localhost;Database=prueba;Username=mpv_app;Password=x";
        valores["ConnectionStrings:Cifrado"] = "Host=localhost;Database=prueba;Username=mpv_cifrado;Password=x";
        valores["Cifrado:Proveedor"] = "VariableDeEntorno";
        valores["Cifrado:ClaveMaestra"] = Convert.ToBase64String(new byte[32]);
        valores["Auditoria:ClaveHuella"] = Convert.ToBase64String(new byte[32]);
        valores["Logotipos:R2:Endpoint"] = "https://cuenta.r2.cloudflarestorage.com";
        valores["Logotipos:R2:ClaveDeAcceso"] = "acceso";
        valores["Logotipos:R2:ClaveSecreta"] = "secreta";
        valores["Documentos:R2:Endpoint"] = "https://cuenta.r2.cloudflarestorage.com";
        valores["Documentos:R2:ClaveDeAcceso"] = "acceso";
        valores["Documentos:R2:ClaveSecreta"] = "secreta";
        valores["MercadoPago:Modo"] = "Prueba";
        return valores;
    }

    private static IConfiguration Configuracion(Dictionary<string, string?> valores)
        => new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

    private static IConfiguration Configuracion(params (string Clave, string? Valor)[] valores)
        => Configuracion(valores.ToDictionary(v => v.Clave, v => v.Valor));

    /// <summary>Igual que la API: ServiceDefaults agrega el manejador estándar de resiliencia a todo cliente HTTP.</summary>
    private static ServiceProvider Registrar(Dictionary<string, string?> valores)
    {
        var servicios = new ServiceCollection().AddLogging();
        servicios.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        return servicios.AgregarEnviadoresReales(Configuracion(valores)).BuildServiceProvider();
    }

    /// <summary>Los clientes registrados, con el manejador estándar de resiliencia, pero con el servidor falso al final de la cadena.</summary>
    private static ServiceProvider RegistrarConServidor(
        ServidorFalso servidor, RegistroEnMemoria registro, Dictionary<string, string?>? valores = null)
    {
        var servicios = new ServiceCollection().AddLogging(l => l.AddProvider(registro).SetMinimumLevel(LogLevel.Trace));
        servicios.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());
        servicios.AgregarEnviadoresReales(Configuracion(valores ?? ConfiguracionCompleta()));
        servicios.AddHttpClient(EnviadorDeCorreoResend.NombreDelCliente).ConfigurePrimaryHttpMessageHandler(() => servidor);
        servicios.AddHttpClient(EnviadorDeSmsTwilio.NombreDelCliente).ConfigurePrimaryHttpMessageHandler(() => servidor);
        return servicios.BuildServiceProvider();
    }

    private static Dictionary<string, string> Formulario(string cuerpo)
        => cuerpo.Split('&').Select(par => par.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0].Replace('+', ' ')), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));

    /// <summary>Proveedor en memoria: graba cada solicitud (con su cuerpo) y responde con la función dada. No usa la red.</summary>
    private sealed class ServidorFalso(Func<PeticionGrabada, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<PeticionGrabada> Peticiones { get; } = [];

        public static HttpResponseMessage Json(HttpStatusCode estado, string json)
            => new(estado) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public EnviadorDeCorreoResend Resend()
            => new(new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(EnviadorDeCorreoResend.DireccionBase) },
                new OpcionesDeResend(ClaveResend, Remitente));

        public EnviadorDeSmsTwilio Twilio(OpcionesDeTwilio? opciones = null, RegistroEnMemoria? registro = null)
        {
            using var fabrica = LoggerFactory.Create(l => l.AddProvider(registro ?? new RegistroEnMemoria()).SetMinimumLevel(LogLevel.Trace));
            return new(new HttpClient(this, disposeHandler: false) { BaseAddress = new Uri(EnviadorDeSmsTwilio.DireccionBase) },
                opciones ?? new OpcionesDeTwilio(CuentaSid, ClaveDeApiSid, SecretoDeApi, ServicioSid),
                fabrica.CreateLogger<EnviadorDeSmsTwilio>());
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var peticion = new PeticionGrabada(
                request.Method,
                request.RequestUri!.AbsoluteUri,
                request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            Peticiones.Add(peticion);
            return responder(peticion);
        }
    }

    private sealed record PeticionGrabada(HttpMethod Metodo, string Url, string? Autorizacion, string? TipoDeContenido, string? Cuerpo);

    /// <summary>Registro en memoria: guarda cada línea formateada y los valores de su estado.</summary>
    private sealed class RegistroEnMemoria : ILoggerProvider
    {
        private readonly List<string> _lineas = [];
        private readonly Lock _candado = new();

        public IReadOnlyList<string> Lineas
        {
            get
            {
                lock (_candado)
                {
                    return [.. _lineas];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Registrador(this, categoryName);

        public void Dispose()
        {
        }

        private void Agregar(string linea)
        {
            lock (_candado)
            {
                _lineas.Add(linea);
            }
        }

        private sealed class Registrador(RegistroEnMemoria destino, string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                destino.Agregar($"{categoria} ámbito {state}");
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var valores = state is IEnumerable<KeyValuePair<string, object?>> pares
                    ? string.Join(' ', pares.Select(p => $"{p.Key}={p.Value}"))
                    : string.Empty;
                destino.Agregar($"{categoria} {formatter(state, exception)} {valores} {exception}");
            }
        }
    }
}
