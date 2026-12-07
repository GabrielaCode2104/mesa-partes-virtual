using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Gestion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Seguridad;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Firmas;

/// <summary>
/// T297 (bloque A de la enmienda 23; FR-234, FR-240, FR-246, FR-247, FR-302, FR-305): <c>POST
/// /gestion/expedientes/{id}/resolver</c> de punta a punta. El director aprueba o deniega y firma el documento de respuesta
/// vigente; la huella se recalcula sobre lo guardado; la vista del expediente firmado comprueba la firma y audita la posible
/// alteración; devolver un resuelto conserva la firma anterior y la nueva decisión firma el documento corregido.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ResolverEndpointTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly byte[] Certificado = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios\n%%EOF");
    private static readonly byte[] Corregido = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios corregido\n%%EOF");

    private EscenarioDeInvitaciones _escenario = null!;
    private SiembraDeGestion _siembra = null!;
    private CuentaDePrueba _director = null!;
    private string _cookieDeDirector = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        _siembra = await SiembraDeGestion.CrearAsync(_escenario, _escenario.InstitucionA, "70");
        _director = await _escenario.CrearCuentaAsync("70000004", "director70@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.Director, institucion: _escenario.InstitucionA);
        _cookieDeDirector = await _escenario.SesionActivaAsync(_director);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- aprobar y denegar ----------

    [Fact]
    public async Task El_director_aprueba_y_firma_y_la_respuesta_trae_la_firma_verificada()
    {
        var (expediente, version) = await ParaAprobacionAsync();

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("resuelto", cuerpo.GetProperty("estado").GetString());
        Assert.Equal(version + 1, cuerpo.GetProperty("version").GetInt32());
        var firma = cuerpo.GetProperty("firma");
        Assert.False(string.IsNullOrWhiteSpace(firma.GetProperty("firmante").GetString()));
        Assert.Equal("aprobado", firma.GetProperty("resultado").GetString());
        Assert.Equal(Huella(Certificado), firma.GetProperty("sha256").GetString());
        Assert.True(firma.GetProperty("documentoIntegro").GetBoolean());
        Assert.Equal(Huella(Certificado), firma.GetProperty("sha256Actual").GetString());
        Assert.Equal(["devolver"], cuerpo.GetProperty("accionesPermitidas").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal("resuelto", cuerpo.GetProperty("movimientos").EnumerateArray().Last().GetProperty("accion").GetString());

        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM firmas WHERE expediente_id = '{expediente}' AND firmante_id = '{_director.Id}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'expediente.resuelto' AND entidad_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'firma.registrada' AND entidad_tipo = 'firma' AND entidad_id = (SELECT id FROM firmas WHERE expediente_id = '{expediente}')"));
    }

    [Fact]
    public async Task El_resuelto_se_queda_en_el_area_que_preparo_la_respuesta_con_la_misma_persona()
    {
        var (expediente, version) = await ParaAprobacionAsync();

        await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM expedientes WHERE id = '{expediente}' AND estado = 'resuelto' " +
            $"AND area_actual_id = '{_siembra.AreaDeLaResponsable}' AND persona_asignada_id = '{_siembra.Responsable.Id}'"));
    }

    [Fact]
    public async Task Denegar_con_motivo_firma_la_denegacion()
    {
        var (expediente, version) = await ParaAprobacionAsync();

        var respuesta = await ResolverAsync(expediente,
            new { versionEsperada = version, resultado = "denegado", motivo = "Las notas de 5.º de primaria no están regularizadas." });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("denegado", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("firma").GetProperty("resultado").GetString());
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM firmas WHERE expediente_id = '{expediente}' AND resultado = 'denegado' AND motivo_cifrado IS NOT NULL"));
    }

    // ---------- rechazos ----------

    [Theory]
    [InlineData("denegado", null)]
    [InlineData("denegado", "   ")]
    [InlineData("aprobado", "Conforme.")]
    public async Task Una_decision_sin_motivo_al_denegar_o_con_motivo_al_aprobar_responde_422_validacion(string resultado, string? motivo)
    {
        var (expediente, version) = await ParaAprobacionAsync();

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version, resultado, motivo });

        await SinFirmarAsync(respuesta, HttpStatusCode.UnprocessableEntity, "validacion", expediente);
    }

    [Fact]
    public async Task Un_motivo_de_501_caracteres_responde_422_validacion()
    {
        var (expediente, version) = await ParaAprobacionAsync();

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version, resultado = "denegado", motivo = new string('m', 501) });

        await SinFirmarAsync(respuesta, HttpStatusCode.UnprocessableEntity, "validacion", expediente);
    }

    [Fact]
    public async Task Si_el_documento_de_respuesta_no_esta_en_el_almacen_responde_422_documento_de_respuesta_requerido()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        await EliminarDelAlmacenAsync(expediente);

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });

        await SinFirmarAsync(respuesta, HttpStatusCode.UnprocessableEntity, "documento_de_respuesta_requerido", expediente);
    }

    [Fact]
    public async Task Quien_no_es_director_recibe_403_sin_permiso()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        var cuerpo = new { versionEsperada = version, resultado = "aprobado" };

        var deLaResponsable = await ResolverAsync(expediente, cuerpo, _siembra.CookieDeResponsable);
        await SinFirmarAsync(deLaResponsable, HttpStatusCode.Forbidden, "sin_permiso", expediente);
        var deMesa = await ResolverAsync(expediente, cuerpo, _siembra.CookieDeMesa);
        await SinFirmarAsync(deMesa, HttpStatusCode.Forbidden, "sin_permiso", expediente);
    }

    [Fact]
    public async Task El_director_beneficiario_del_expediente_recibe_403_expediente_propio_auditado()
    {
        var expediente = await _siembra.PresentarAsync(cuerpo: new
        {
            tramiteId = _siembra.Tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Hijo del director", dni = _director.Dni, situacion = "estudiante", grado = "3.º de secundaria" },
            relacion = "padre",
        });
        var version = await _siembra.ParaAprobacionAsync(expediente, Certificado);

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });

        await SinFirmarAsync(respuesta, HttpStatusCode.Forbidden, "expediente_propio", expediente);
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'expediente.acceso_denegado_propio' AND entidad_id = '{expediente}'"));
    }

    [Fact]
    public async Task Con_una_version_vieja_responde_409_conflicto_de_estado()
    {
        var (expediente, version) = await ParaAprobacionAsync();

        var respuesta = await ResolverAsync(expediente, new { versionEsperada = version - 1, resultado = "aprobado" });

        await SinFirmarAsync(respuesta, HttpStatusCode.Conflict, "conflicto_de_estado", expediente);
    }

    // ---------- verificación posterior ----------

    [Fact]
    public async Task Al_abrir_un_expediente_firmado_cuyo_documento_cambio_informa_la_posible_alteracion_y_la_audita()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });
        var alterado = Encoding.ASCII.GetBytes("%PDF-1.7\ncertificado de estudios alterado\n%%EOF");
        await ReemplazarEnElAlmacenAsync(expediente, alterado);

        var firma = (await ObtenerAsync(expediente)).GetProperty("firma");

        Assert.False(firma.GetProperty("documentoIntegro").GetBoolean());
        Assert.Equal(Huella(Certificado), firma.GetProperty("sha256").GetString());
        Assert.Equal(Huella(alterado), firma.GetProperty("sha256Actual").GetString());
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'firma.alteracion_detectada' AND entidad_tipo = 'firma' " +
            $"AND entidad_id = (SELECT id FROM firmas WHERE expediente_id = '{expediente}')"));
    }

    [Fact]
    public async Task Si_el_documento_firmado_ya_no_esta_no_esta_integro_y_no_trae_huella_actual()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });
        await EliminarDelAlmacenAsync(expediente);

        var firma = (await ObtenerAsync(expediente)).GetProperty("firma");

        Assert.False(firma.GetProperty("documentoIntegro").GetBoolean());
        Assert.False(firma.TryGetProperty("sha256Actual", out _));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'firma.alteracion_detectada'"));
    }

    // ---------- devolver y volver a firmar ----------

    [Fact]
    public async Task Devolver_un_resuelto_conserva_la_firma_y_la_nueva_decision_firma_el_documento_corregido()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        await ResolverAsync(expediente, new { versionEsperada = version, resultado = "aprobado" });

        var devuelto = await _siembra.AccionAsync(expediente, "devolver",
            new { versionEsperada = version + 1, motivo = "El certificado tiene un error en el grado." }, _siembra.CookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, devuelto.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(devuelto);
        Assert.Equal("en_atencion", cuerpo.GetProperty("estado").GetString());
        Assert.False(cuerpo.TryGetProperty("firma", out _));

        var nuevaVersion = await AdjuntarYEnviarAsync(expediente, Corregido, cuerpo.GetProperty("version").GetInt32());
        var otra = await ResolverAsync(expediente, new { versionEsperada = nuevaVersion, resultado = "aprobado" });

        Assert.Equal(HttpStatusCode.OK, otra.StatusCode);
        Assert.Equal(Huella(Corregido), (await EscenarioDeInvitaciones.JsonAsync(otra)).GetProperty("firma").GetProperty("sha256").GetString());
        Assert.Equal(2, await _escenario.ContarAsync($"SELECT count(*) FROM firmas WHERE expediente_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM firmas WHERE expediente_id = '{expediente}' AND sha256 = '{Huella(Certificado)}'"));
    }

    [Fact]
    public async Task Si_el_director_devuelve_y_se_adjunta_otro_documento_se_firma_el_ultimo()
    {
        var (expediente, version) = await ParaAprobacionAsync();
        var devuelto = await _siembra.AccionAsync(expediente, "devolver",
            new { versionEsperada = version, motivo = "Falta el sello." }, _cookieDeDirector);
        Assert.Equal(HttpStatusCode.OK, devuelto.StatusCode);
        var nuevaVersion = await AdjuntarYEnviarAsync(expediente, Corregido, (await EscenarioDeInvitaciones.JsonAsync(devuelto)).GetProperty("version").GetInt32());

        var resuelto = await ResolverAsync(expediente, new { versionEsperada = nuevaVersion, resultado = "aprobado" });

        Assert.Equal(HttpStatusCode.OK, resuelto.StatusCode);
        Assert.Equal(Huella(Corregido), (await EscenarioDeInvitaciones.JsonAsync(resuelto)).GetProperty("firma").GetProperty("sha256").GetString());
    }

    // ---------- ayudantes ----------

    private static string Huella(byte[] contenido) => Convert.ToHexStringLower(SHA256.HashData(contenido));

    private async Task<(Guid Expediente, int Version)> ParaAprobacionAsync()
    {
        var expediente = await _siembra.PresentarAsync();
        return (expediente, await _siembra.ParaAprobacionAsync(expediente, Certificado));
    }

    private Task<HttpResponseMessage> ResolverAsync(Guid expediente, object cuerpo, string? cookie = null)
        => _siembra.AccionAsync(expediente, "resolver", cuerpo, cookie ?? _cookieDeDirector);

    private async Task<JsonElement> ObtenerAsync(Guid expediente)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/expedientes/{expediente}", _siembra.Subdominio, cookie: _cookieDeDirector);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    /// <summary>La responsable adjunta otra respuesta y la envía a aprobación; devuelve la versión.</summary>
    private async Task<int> AdjuntarYEnviarAsync(Guid expediente, byte[] contenido, int version)
    {
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var formulario = new MultipartFormDataContent
        {
            { archivo, "archivo", "respuesta-corregida.pdf" },
            { new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "versionEsperada" },
        };
        var adjunto = await SiembraDePresentacion.PedirConContenidoAsync(
            _escenario, HttpMethod.Post, $"/gestion/expedientes/{expediente}/respuesta", _siembra.Subdominio, formulario, _siembra.CookieDeResponsable);
        Assert.Equal(HttpStatusCode.Created, adjunto.StatusCode);
        var enviado = await _siembra.AccionAsync(expediente, "enviar-a-aprobacion", new { versionEsperada = version }, _siembra.CookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, enviado.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(enviado)).GetProperty("version").GetInt32();
    }

    /// <summary>El rechazo con su código, sin firma ni movimiento <c>resuelto</c> y con el expediente aún para aprobación.</summary>
    private async Task SinFirmarAsync(HttpResponseMessage respuesta, HttpStatusCode estado, string codigo, Guid expediente)
    {
        Assert.Equal(estado, respuesta.StatusCode);
        Assert.Equal(codigo, (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM firmas WHERE expediente_id = '{expediente}'"));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM expedientes WHERE id = '{expediente}' AND estado = 'para_aprobacion'"));
    }

    /// <summary>El último documento de respuesta del expediente (id y clave del objeto), leído de la base.</summary>
    private async Task<(Guid Id, string Clave)> RespuestaAsync(Guid expediente)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT id, clave_objeto FROM adjuntos WHERE expediente_id = @e AND rol = 'respuesta' ORDER BY subido_en DESC LIMIT 1", conexion);
        comando.Parameters.AddWithValue("e", expediente);
        await using var lector = await comando.ExecuteReaderAsync(Ct);
        Assert.True(await lector.ReadAsync(Ct));
        return (lector.GetGuid(0), lector.GetString(1));
    }

    private async Task ReemplazarEnElAlmacenAsync(Guid expediente, byte[] contenido)
    {
        var (id, clave) = await RespuestaAsync(expediente);
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        await ambito.ServiceProvider.GetRequiredService<IAlmacenDeDocumentos>().GuardarAsync(_escenario.InstitucionA, id, clave, contenido, Ct);
    }

    private async Task EliminarDelAlmacenAsync(Guid expediente)
    {
        var (_, clave) = await RespuestaAsync(expediente);
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        await ambito.ServiceProvider.GetRequiredService<IAlmacenDeDocumentos>().EliminarAsync(clave, Ct);
    }
}
