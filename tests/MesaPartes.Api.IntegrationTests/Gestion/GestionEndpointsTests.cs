using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Gestion;

/// <summary>
/// T281 (FR-230, FR-232, FR-234 a FR-240): endpoints de <c>Gestion</c> con la API real y PostgreSQL. El trámite gratuito tiene la
/// ruta Mesa de partes (revisar requisitos), el área de la responsable (atender) y Dirección (aprobar y firmar). Los expedientes se
/// presentan por la API, así que entran en revisión. Fallan hasta que T289 y T290 creen las consultas, las migraciones y el
/// controlador.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class GestionEndpointsTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Sub = ApoyoDeAcceso.SubdominioA;
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 documento de prueba");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
    private static readonly string[] RequisitoCualquiera = ["solicitud"];

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private Guid _areaDeLaResponsable;
    private Guid _areaDeLaOtraResponsable;
    private CuentaDePrueba _mesa = null!;
    private CuentaDePrueba _responsable = null!;
    private string _cookieDeMesa = null!;
    private string _cookieDeResponsable = null!;
    private string _cookieDeOtraResponsable = null!;
    private string _cookieDeDirector = null!;
    private string _cookieDeRosa = null!;
    private string _cookieDeAdministrador = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });

        var administrador = await _escenario.CrearCuentaAsync("60000001", "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookieDeAdministrador = await _escenario.SesionActivaAsync(administrador);
        _cookieDeAdministrador = cookieDeAdministrador;
        var areaDeMesa = await CrearAreaAsync(cookieDeAdministrador, "Mesa de partes");
        var direccion = await CrearAreaAsync(cookieDeAdministrador, "Dirección");

        _responsable = await _escenario.CrearCuentaAsync("60000002", "secretaria@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.ResponsableDeArea);
        _areaDeLaResponsable = await AreaDelPerfilAsync(_responsable.Id);
        var otraResponsable = await _escenario.CrearCuentaAsync("60000003", "tesoreria@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.ResponsableDeArea);
        _areaDeLaOtraResponsable = await AreaDelPerfilAsync(otraResponsable.Id);
        var director = await _escenario.CrearCuentaAsync("60000004", "director@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.Director);
        _mesa = await _escenario.CrearCuentaAsync("60000005", "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);

        var tramos = Enumerable.Range(1, 5).Select(d => new { diaSemana = d, horaApertura = "08:00", horaCierre = "17:00" }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Put, "/admin/horario", Sub, new { tramos }, cookieDeAdministrador)).StatusCode);
        var tramite = await _escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", Sub, new
        {
            nombre = "Constancia de estudios",
            descripcion = "Documento de prueba.",
            costo = "0.00",
            plazoDiasHabiles = 10,
            areaId = areaDeMesa,
            activo = true,
            requisitos = new[] { new { texto = "Solicitud firmada", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Solicitud", condicion = "siempre" } },
            ruta = new[]
            {
                new { areaId = areaDeMesa, accion = "revisar_requisitos" },
                // T489: el documento resultado lo sube el área del paso «Aprobar y firmar»; aquí es la de la responsable.
                new { areaId = _areaDeLaResponsable, accion = "aprobar_firmar" },
                new { areaId = direccion, accion = "revisar_visto_bueno" },
            },
        }, cookieDeAdministrador);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);
        _tramite = (await EscenarioDeInvitaciones.JsonAsync(tramite)).GetProperty("tramite").GetProperty("id").GetGuid();

        (_, _cookieDeRosa) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40123456", "rosa@ejemplo.pe");
        _cookieDeMesa = await _escenario.SesionActivaAsync(_mesa);
        _cookieDeResponsable = await _escenario.SesionActivaAsync(_responsable);
        _cookieDeOtraResponsable = await _escenario.SesionActivaAsync(otraResponsable);
        _cookieDeDirector = await _escenario.SesionActivaAsync(director);
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- apoyo ----------

    private async Task<Guid> CrearAreaAsync(string cookie, string nombre)
    {
        var area = await _escenario.PedirAsync(HttpMethod.Post, "/admin/areas", Sub, new { nombre, descripcion = "Área de prueba" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> AreaDelPerfilAsync(Guid usuarioId)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT area_id FROM perfiles_personal WHERE usuario_id = @u", conexion);
        comando.Parameters.AddWithValue("u", usuarioId);
        return (Guid)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>Presenta por la API un trámite (para sí o en representación) con la solicitud adjunta; devuelve el expediente.</summary>
    private async Task<Guid> PresentarAsync(string cookie, object? cuerpo = null)
    {
        var borrador = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub,
            cuerpo ?? new { tramiteId = _tramite, paraQuien = "propio", condicionPropia = new { situacion = "exalumno", anioEgreso = 2019 } }, cookie);
        Assert.Equal(HttpStatusCode.Created, borrador.StatusCode);
        var json = await EscenarioDeInvitaciones.JsonAsync(borrador);
        var id = json.GetProperty("id").GetGuid();
        var requisito = json.GetProperty("requisitos").EnumerateArray().Single(r => r.GetProperty("texto").GetString() == "Solicitud firmada").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await SiembraDePresentacion.SubirAsync(_escenario, Sub, cookie, id, requisito, Pdf)).StatusCode);
        var enviado = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, cookie, id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, enviado.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(enviado)).GetProperty("id").GetGuid();
    }

    /// <summary>Da casilla activa a una cuenta del personal, que así también puede presentar (FR-010).</summary>
    private async Task<string> PersonalConCasillaAsync(string dni, string correo)
    {
        var cuenta = await _escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        await using (var ambito = _escenario.Ambito(_escenario.InstitucionA))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            db.Set<Casilla>().Add(Casilla.Activar(_escenario.InstitucionA, cuenta.Id, _escenario.Reloj.AhoraUtc));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return await _escenario.SesionActivaAsync(cuenta);
    }

    private Task<HttpResponseMessage> ObtenerAsync(Guid expediente, string cookie)
        => _escenario.PedirAsync(HttpMethod.Get, $"/gestion/expedientes/{expediente}", Sub, cookie: cookie);

    private async Task<JsonElement> ExpedienteAsync(Guid expediente, string? cookie = null)
    {
        var respuesta = await ObtenerAsync(expediente, cookie ?? _cookieDeMesa);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private Task<HttpResponseMessage> AccionAsync(Guid expediente, string accion, object cuerpo, string cookie)
        => _escenario.PedirAsync(HttpMethod.Post, $"/gestion/expedientes/{expediente}/{accion}", Sub, cuerpo, cookie);

    /// <summary>Las filas de la lista de verificación del expediente, todas conformes salvo las indicadas.</summary>
    private async Task<object[]> VerificacionesAsync(Guid expediente, params string[] noConformes)
        => [.. (await ExpedienteAsync(expediente)).GetProperty("requisitosAVerificar").EnumerateArray()
            .Select(r => r.GetProperty("clave").GetString()!)
            .Select(clave => new { clave, conforme = !noConformes.Contains(clave) })];

    private async Task<HttpResponseMessage> VerificarYDerivarAsync(Guid expediente, int version = 1, object? destino = null, string? motivoDesvio = null)
        => await AccionAsync(expediente, "verificar-y-derivar",
            new { versionEsperada = version, verificaciones = await VerificacionesAsync(expediente), destino, indicacion = "Atender con prioridad.", motivoDesvio },
            _cookieDeMesa);

    private Task<HttpResponseMessage> AdjuntarAsync(Guid expediente, byte[] contenido, string nombre, string tipo, int version)
    {
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        var formulario = new MultipartFormDataContent { { archivo, "archivo", nombre }, { new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "versionEsperada" } };
        return SiembraDePresentacion.PedirConContenidoAsync(_escenario, HttpMethod.Post, $"/gestion/expedientes/{expediente}/respuesta", Sub, formulario, _cookieDeResponsable);
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString();

    private static async Task<string?> EstadoAsync(HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("estado").GetString();

    private async Task<List<Guid>> BandejaAsync(string vista, string cookie)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/bandeja?vista={vista}", Sub, cookie: cookie);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return [.. (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("id").GetGuid())];
    }

    private Task<long> AuditoriasAsync(string accion, Guid expediente)
        => _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{accion}' AND entidad_id = '{expediente}'");

    // ---------- bandejas y permisos por rol ----------

    /// <summary>T485 (enmienda 32, FR-308, FR-310, R-234): el 404 que recibía Secretaría académica al abrir la solicitud del administrado.</summary>
    [Fact]
    public async Task El_personal_abre_los_documentos_del_legajo_segun_su_area_y_el_resto_recibe_403()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);
        var documento = (await ExpedienteAsync(expediente)).GetProperty("adjuntos").EnumerateArray().First().GetProperty("id").GetGuid();
        var ruta = $"/gestion/expedientes/{expediente}/documentos/{documento}/contenido";

        var deLaResponsable = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: _cookieDeResponsable);
        var rutaDelAdministrado = await _escenario.PedirAsync(
            HttpMethod.Get, $"/expedientes/{expediente}/adjuntos/{documento}/contenido", Sub, cookie: _cookieDeResponsable);
        var deMesa = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: _cookieDeMesa);
        var delDirector = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: _cookieDeDirector);
        var deLaOtra = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: _cookieDeOtraResponsable);
        var inexistente = await _escenario.PedirAsync(
            HttpMethod.Get, $"/gestion/expedientes/{expediente}/documentos/{Guid.NewGuid()}/contenido", Sub, cookie: _cookieDeResponsable);

        Assert.Equal(HttpStatusCode.OK, deLaResponsable.StatusCode);
        Assert.Equal(Pdf, await deLaResponsable.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal("nosniff", deLaResponsable.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(HttpStatusCode.OK, rutaDelAdministrado.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deMesa.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delDirector.StatusCode); // su área no tiene el expediente ni está en la ruta y aún no está para aprobación
        Assert.Equal(HttpStatusCode.Forbidden, deLaOtra.StatusCode);
        Assert.Equal("sin_permiso", await CodigoAsync(deLaOtra));
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    /// <summary>T493 (enmienda 32, FR-315, FR-295): el seguimiento lista, de solo lectura, lo que pasó por mi área con «Ahora en».</summary>
    [Fact]
    public async Task El_seguimiento_lista_lo_que_paso_por_mi_area_con_su_area_actual_y_no_lo_de_otra_area()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);

        var deMesa = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=seguimiento", Sub, cookie: _cookieDeMesa);
        var alias = await BandejaAsync("en_tramite", _cookieDeMesa);
        var deLaResponsable = await BandejaAsync("seguimiento", _cookieDeResponsable);
        var deOtraArea = await BandejaAsync("seguimiento", _cookieDeOtraResponsable);

        Assert.Equal(HttpStatusCode.OK, deMesa.StatusCode);
        var elemento = (await EscenarioDeInvitaciones.JsonAsync(deMesa)).GetProperty("elementos").EnumerateArray()
            .Single(e => e.GetProperty("id").GetGuid() == expediente);
        Assert.Equal("derivado", elemento.GetProperty("estado").GetString());
        Assert.False(string.IsNullOrWhiteSpace(elemento.GetProperty("areaActual").GetString()));
        Assert.DoesNotContain(Guid.Empty.ToString(), elemento.GetProperty("areaActual").GetString()!);
        Assert.Contains(expediente, alias);
        Assert.Contains(expediente, deLaResponsable);
        Assert.DoesNotContain(expediente, deOtraArea);
        Assert.Equal(HttpStatusCode.Forbidden, (await _escenario.PedirAsync(
            HttpMethod.Get, "/gestion/bandeja?vista=en_tramite", Sub, cookie: _cookieDeResponsable)).StatusCode);
    }

    /// <summary>T491 (enmienda 32, FR-313): el visto bueno solo existe en un paso de visto bueno y pide la versión.</summary>
    [Fact]
    public async Task Dar_visto_bueno_en_el_paso_de_aprobar_y_firmar_responde_409_y_sin_version_responde_validacion()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(
            HttpMethod.Post, $"/gestion/expedientes/{expediente}/tomar", Sub, new { versionEsperada = 2 }, _cookieDeResponsable)).StatusCode);

        var sinVersion = await _escenario.PedirAsync(
            HttpMethod.Post, $"/gestion/expedientes/{expediente}/dar-visto-bueno-y-derivar", Sub, new { }, _cookieDeResponsable);
        var enAprobarYFirmar = await _escenario.PedirAsync(
            HttpMethod.Post, $"/gestion/expedientes/{expediente}/dar-visto-bueno-y-derivar", Sub, new { versionEsperada = 3 }, _cookieDeResponsable);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinVersion.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, enAprobarYFirmar.StatusCode);
        Assert.Equal("transicion_no_permitida", (await EscenarioDeInvitaciones.JsonAsync(enAprobarYFirmar)).GetProperty("codigo").GetString());
    }

    /// <summary>T488 (enmienda 32, FR-309, FR-311): documentos internos de la oficina que tiene el expediente.</summary>
    [Fact]
    public async Task La_oficina_que_tiene_el_expediente_adjunta_un_documento_interno_y_el_administrado_no_lo_abre()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);

        HttpResponseMessage Subir(string cookie)
        {
            var archivo = new ByteArrayContent(Pdf);
            archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            var formulario = new MultipartFormDataContent { { archivo, "archivo", "Informe interno.pdf" } };
            return SiembraDePresentacion.PedirConContenidoAsync(
                _escenario, HttpMethod.Post, $"/gestion/expedientes/{expediente}/documentos-internos", Sub, formulario, cookie).GetAwaiter().GetResult();
        }

        var deLaOtra = Subir(_cookieDeOtraResponsable);
        var subido = Subir(_cookieDeResponsable);

        Assert.Equal(HttpStatusCode.Forbidden, deLaOtra.StatusCode);
        Assert.Equal(HttpStatusCode.Created, subido.StatusCode);
        var id = (await EscenarioDeInvitaciones.JsonAsync(subido)).GetProperty("id").GetGuid();
        Assert.Equal("interno", (await EscenarioDeInvitaciones.JsonAsync(subido)).GetProperty("rol").GetString());
        var legajo = (await ExpedienteAsync(expediente, _cookieDeResponsable)).GetProperty("legajo");
        Assert.Equal(id, legajo.GetProperty("documentosInternos").EnumerateArray().Single().GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(
            HttpMethod.Get, $"/gestion/expedientes/{expediente}/documentos/{id}/contenido", Sub, cookie: _cookieDeResponsable)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(
            HttpMethod.Get, $"/expedientes/{expediente}/adjuntos/{id}/contenido", Sub, cookie: _cookieDeRosa)).StatusCode);
    }

    /// <summary>
    /// T518 (enmienda 33, FR-329): un documento interno nunca es el documento resultado. No sale como «documentoResultado» del
    /// legajo, su rol sigue siendo «interno» y no cuenta como documento de respuesta para enviar a aprobación. Guarda de la regla:
    /// el diagnóstico no encontró ninguna ruta que lo promueva.
    /// </summary>
    [Fact]
    public async Task Un_documento_interno_no_se_convierte_en_documento_resultado_ni_basta_para_enviar_a_aprobacion()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AccionAsync(expediente, "tomar", new { versionEsperada = 2 }, _cookieDeResponsable)).StatusCode);

        var archivo = new ByteArrayContent(Pdf);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var formulario = new MultipartFormDataContent { { archivo, "archivo", "Informe interno.pdf" } };
        var subido = await SiembraDePresentacion.PedirConContenidoAsync(
            _escenario, HttpMethod.Post, $"/gestion/expedientes/{expediente}/documentos-internos", Sub, formulario, _cookieDeResponsable);
        Assert.Equal(HttpStatusCode.Created, subido.StatusCode);

        var vista = await ExpedienteAsync(expediente, _cookieDeResponsable);
        var legajo = vista.GetProperty("legajo");
        Assert.Single(legajo.GetProperty("documentosInternos").EnumerateArray());
        Assert.False(legajo.TryGetProperty("documentoResultado", out var resultado) && resultado.ValueKind != JsonValueKind.Null);
        Assert.DoesNotContain(vista.GetProperty("adjuntos").EnumerateArray(), a => a.GetProperty("rol").GetString() == "respuesta");

        var enviado = await AccionAsync(expediente, "enviar-a-aprobacion", new { versionEsperada = 3 }, _cookieDeResponsable);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, enviado.StatusCode);
        Assert.Equal("documento_de_respuesta_requerido", await CodigoAsync(enviado));
    }

    [Fact]
    public async Task Cada_rol_ve_su_bandeja_y_otra_vista_es_403_sin_permiso()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);

        var deMesa = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=en_revision", Sub, cookie: _cookieDeMesa);
        var ajena = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=en_revision", Sub, cookie: _cookieDeResponsable);
        var delDirector = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=derivados", Sub, cookie: _cookieDeDirector);
        var delAdministrado = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=en_revision", Sub, cookie: _cookieDeRosa);
        var sinSesion = await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=en_revision", Sub);

        Assert.Equal(HttpStatusCode.OK, deMesa.StatusCode);
        var pagina = await EscenarioDeInvitaciones.JsonAsync(deMesa);
        var elemento = Assert.Single(pagina.GetProperty("elementos").EnumerateArray());
        Assert.Equal(expediente, elemento.GetProperty("id").GetGuid());
        Assert.Equal("en_revision", elemento.GetProperty("estado").GetString());
        Assert.Equal(1, elemento.GetProperty("version").GetInt32());
        Assert.Equal(1, pagina.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, ajena.StatusCode);
        Assert.Equal("sin_permiso", await CodigoAsync(ajena));
        Assert.Equal(HttpStatusCode.Forbidden, delDirector.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delAdministrado.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
    }

    [Fact]
    public async Task El_expediente_de_gestion_trae_la_hoja_de_ruta_y_el_dni_oculto_sin_el_dni_completo()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);

        var respuesta = await ObtenerAsync(expediente, _cookieDeMesa);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("40123456", texto, StringComparison.Ordinal);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("4•••••56", cuerpo.GetProperty("solicitante").GetProperty("dniOculto").GetString());
        Assert.Equal("en_revision", cuerpo.GetProperty("estado").GetString());
        Assert.Equal(1, cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(["presentado"], cuerpo.GetProperty("movimientos").EnumerateArray().Select(m => m.GetProperty("accion").GetString()));
        Assert.Equal(["Solicitud firmada"], cuerpo.GetProperty("requisitosAVerificar").EnumerateArray().Select(r => r.GetProperty("texto").GetString()));
        Assert.Equal(3, cuerpo.GetProperty("ruta").GetArrayLength());
        Assert.Equal(["verificar_y_derivar", "observar"], cuerpo.GetProperty("accionesPermitidas").EnumerateArray().Select(a => a.GetString()));
    }

    [Fact]
    public async Task Un_expediente_inexistente_es_404_no_encontrado()
    {
        var respuesta = await ObtenerAsync(Guid.CreateVersion7(), _cookieDeMesa);

        // Una ruta que no existe también es 404 no_encontrado («No se encontró lo solicitado.»): el título es el que distingue
        // al expediente inexistente.
        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("no_encontrado", await CodigoAsync(respuesta));
        Assert.Equal("El expediente no existe.", await respuesta.TituloDelProblemaAsync());
    }

    // ---------- derivación completa ----------

    [Fact]
    public async Task Verificar_derivar_tomar_responder_y_enviar_a_aprobacion_deja_la_hoja_de_ruta_y_la_auditoria()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);

        var derivado = await VerificarYDerivarAsync(expediente);
        Assert.Equal(HttpStatusCode.OK, derivado.StatusCode);
        Assert.Equal("derivado", await EstadoAsync(derivado));
        Assert.Contains(expediente, await BandejaAsync("derivados", _cookieDeResponsable));
        Assert.DoesNotContain(expediente, await BandejaAsync("derivados", _cookieDeOtraResponsable));
        Assert.DoesNotContain(expediente, await BandejaAsync("en_revision", _cookieDeMesa));

        var tomado = await AccionAsync(expediente, "tomar", new { versionEsperada = 2 }, _cookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, tomado.StatusCode);
        Assert.Equal("en_atencion", await EstadoAsync(tomado));

        var imagen = await AdjuntarAsync(expediente, Png, "respuesta.png", "image/png", 3);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, imagen.StatusCode);
        Assert.Equal("archivo_no_permitido", await CodigoAsync(imagen));
        var respuesta = await AdjuntarAsync(expediente, Pdf, "respuesta.pdf", "application/pdf", 3);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal("respuesta", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("rol").GetString());

        var enviado = await AccionAsync(expediente, "enviar-a-aprobacion", new { versionEsperada = 3 }, _cookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, enviado.StatusCode);
        Assert.Equal("para_aprobacion", await EstadoAsync(enviado));
        Assert.Contains(expediente, await BandejaAsync("para_aprobacion", _cookieDeDirector));

        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(enviado);
        var movimientos = cuerpo.GetProperty("movimientos").EnumerateArray().ToList();
        Assert.Equal(["presentado", "verificado", "derivado", "tomado", "enviado_a_aprobacion"], movimientos.Select(m => m.GetProperty("accion").GetString()));
        Assert.Equal([1, 2, 3, 4, 5], movimientos.Select(m => m.GetProperty("secuencia").GetInt32()));
        Assert.Equal("Atender con prioridad.", movimientos[2].GetProperty("comentario").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM verificaciones_requisito WHERE conforme"));
        foreach (var accion in new[] { "expediente.verificado", "expediente.derivado", "expediente.tomado", "expediente.enviado_a_aprobacion" })
        {
            Assert.Equal(1, await AuditoriasAsync(accion, expediente));
        }
    }

    [Fact]
    public async Task La_responsable_de_otra_area_no_toma_el_expediente_y_no_tiene_acciones()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);

        var tomar = await AccionAsync(expediente, "tomar", new { versionEsperada = 2 }, _cookieDeOtraResponsable);
        var vista = await ExpedienteAsync(expediente, _cookieDeOtraResponsable);

        Assert.Equal(HttpStatusCode.Forbidden, tomar.StatusCode);
        Assert.Equal("sin_permiso", await CodigoAsync(tomar));
        Assert.Empty(vista.GetProperty("accionesPermitidas").EnumerateArray());
    }

    [Fact]
    public async Task Derivar_fuera_de_la_ruta_exige_motivo_y_queda_marcado_como_desvio()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var otraArea = await AreaDelPerfilAsync((await _escenario.CrearCuentaAsync("60000009", "otra@ejemplo.pe", rolDePersonal: Roles.ResponsableDeArea)).Id);

        var sinMotivo = await VerificarYDerivarAsync(expediente, destino: new { areaId = otraArea });
        var conMotivo = await VerificarYDerivarAsync(expediente, destino: new { areaId = otraArea }, motivoDesvio: "Lo atiende Tesorería este mes.");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.StatusCode);
        Assert.Equal("validacion", await CodigoAsync(sinMotivo));
        Assert.Equal(HttpStatusCode.OK, conMotivo.StatusCode);
        var derivado = (await EscenarioDeInvitaciones.JsonAsync(conMotivo)).GetProperty("movimientos").EnumerateArray().Last();
        Assert.True(derivado.GetProperty("esDesvio").GetBoolean());
        Assert.StartsWith("Lo atiende Tesorería este mes.", derivado.GetProperty("comentario").GetString(), StringComparison.Ordinal);
        Assert.Equal(1, await AuditoriasAsync("expediente.desvio", expediente));
    }

    // ---------- áreas de destino (T392, enmienda 14) ----------

    private Task<HttpResponseMessage> AreasAsync(string? cookie) => _escenario.PedirAsync(HttpMethod.Get, "/gestion/areas", Sub, cookie: cookie);

    [Fact]
    public async Task Las_areas_de_destino_son_las_activas_ordenadas_por_nombre_para_el_personal_de_gestion()
    {
        await CrearAreaAsync(_cookieDeAdministrador, "Coordinación académica");
        var archivo = await CrearAreaAsync(_cookieDeAdministrador, "Archivo central");
        var desactivada = await _escenario.PedirAsync(HttpMethod.Post, $"/admin/areas/{archivo}/desactivar", Sub, cookie: _cookieDeAdministrador);
        Assert.Equal(HttpStatusCode.NoContent, desactivada.StatusCode);
        string[] esperadas = ["Área de 60000002", "Área de 60000003", "Coordinación académica", "Dirección", "Mesa de partes"];

        foreach (var cookie in new[] { _cookieDeMesa, _cookieDeResponsable, _cookieDeDirector })
        {
            var respuesta = await AreasAsync(cookie);

            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            var areas = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("areas").EnumerateArray().ToList();
            Assert.Equal(esperadas, areas.Select(a => a.GetProperty("nombre").GetString()));
            Assert.DoesNotContain(archivo, areas.Select(a => a.GetProperty("id").GetGuid()));
        }
    }

    [Fact]
    public async Task Las_areas_de_destino_son_403_para_el_administrado_y_el_administrador_y_401_sin_sesion()
    {
        var delAdministrado = await AreasAsync(_cookieDeRosa);
        var delAdministrador = await AreasAsync(_cookieDeAdministrador);
        var sinSesion = await AreasAsync(null);

        Assert.Equal(HttpStatusCode.Forbidden, delAdministrado.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delAdministrador.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
    }

    [Fact]
    public async Task La_ruta_sugerida_trae_el_area_de_cada_paso_y_derivar_a_otra_area_de_la_lista_con_motivo_es_un_desvio()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var areas = (await EscenarioDeInvitaciones.JsonAsync(await AreasAsync(_cookieDeMesa))).GetProperty("areas").EnumerateArray()
            .ToDictionary(a => a.GetProperty("nombre").GetString()!, a => a.GetProperty("id").GetGuid());

        var ruta = (await ExpedienteAsync(expediente)).GetProperty("ruta").EnumerateArray()
            .Select(p => p.TryGetProperty("areaId", out var areaId) ? areaId.GetGuid() : Guid.Empty);

        // Enmienda 19 (FR-293): el desvío va a un área de la lista que alguien atiende, la de la otra responsable.
        var derivado = await VerificarYDerivarAsync(
            expediente, destino: new { areaId = _areaDeLaOtraResponsable }, motivoDesvio: "Requiere revisión de tesorería previa.");

        Assert.Equal([areas["Mesa de partes"], _areaDeLaResponsable, areas["Dirección"]], ruta);
        Assert.Equal(HttpStatusCode.OK, derivado.StatusCode);
        var movimiento = (await EscenarioDeInvitaciones.JsonAsync(derivado)).GetProperty("movimientos").EnumerateArray().Last();
        Assert.True(movimiento.GetProperty("esDesvio").GetBoolean());
    }

    [Fact]
    public async Task Con_un_requisito_no_conforme_no_se_deriva_y_es_422_requisito_faltante()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var clave = (await ExpedienteAsync(expediente)).GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!;

        var respuesta = await AccionAsync(expediente, "verificar-y-derivar",
            new { versionEsperada = 1, verificaciones = await VerificacionesAsync(expediente, clave) }, _cookieDeMesa);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("requisito_faltante", await CodigoAsync(respuesta));
        var despues = await ExpedienteAsync(expediente);
        Assert.Equal("en_revision", despues.GetProperty("estado").GetString());
        Assert.Equal(1, despues.GetProperty("version").GetInt32());
    }

    // ---------- el director atiende su área y no se deriva a un área sin personal (T402, enmienda 19) ----------

    [Fact]
    public async Task El_director_con_area_ve_lo_derivado_a_su_area_y_lo_toma()
    {
        // FR-237: un director con el área Dirección asignada.
        var cuenta = await _escenario.CrearCuentaAsync("60000010", "directora@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.Director);
        var areas = (await EscenarioDeInvitaciones.JsonAsync(await AreasAsync(_cookieDeMesa))).GetProperty("areas").EnumerateArray()
            .ToDictionary(a => a.GetProperty("nombre").GetString()!, a => a.GetProperty("id").GetGuid());
        await using (var conexion = await _escenario.AbrirComoPropietarioAsync())
        await using (var comando = new NpgsqlCommand("UPDATE perfiles_personal SET area_id = @a WHERE usuario_id = @u", conexion))
        {
            comando.Parameters.AddWithValue("a", areas["Dirección"]);
            comando.Parameters.AddWithValue("u", cuenta.Id);
            Assert.Equal(1, await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        }

        var cookie = await _escenario.SesionActivaAsync(cuenta);
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(
            expediente, destino: new { areaId = areas["Dirección"] }, motivoDesvio: "La dirección lo atiende directamente.")).StatusCode);

        var derivados = await BandejaAsync("derivados", cookie);
        var vista = await ExpedienteAsync(expediente, cookie);
        var tomado = await AccionAsync(expediente, "tomar", new { versionEsperada = 2 }, cookie);

        Assert.Contains(expediente, derivados);
        Assert.Equal(["tomar", "devolver"], vista.GetProperty("accionesPermitidas").EnumerateArray().Select(a => a.GetString()));
        Assert.Equal(HttpStatusCode.OK, tomado.StatusCode);
        Assert.Equal("en_atencion", await EstadoAsync(tomado));
        Assert.Contains(expediente, await BandejaAsync("en_atencion", cookie));
        Assert.DoesNotContain(expediente, await BandejaAsync("derivados", _cookieDeResponsable));
    }

    [Fact]
    public async Task Verificar_y_derivar_a_un_area_sin_personal_es_409_area_sin_personal_y_las_areas_lo_marcan()
    {
        // FR-293.
        var sinPersonal = await CrearAreaAsync(_cookieDeAdministrador, "Coordinación académica");
        var expediente = await PresentarAsync(_cookieDeRosa);

        var areas = (await EscenarioDeInvitaciones.JsonAsync(await AreasAsync(_cookieDeMesa))).GetProperty("areas").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetGuid(), a => a.GetProperty("atendida").GetBoolean());
        var respuesta = await VerificarYDerivarAsync(expediente, destino: new { areaId = sinPersonal }, motivoDesvio: "Requiere revisión académica previa.");

        Assert.False(areas[sinPersonal]);
        Assert.True(areas[_areaDeLaResponsable]);
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("area_sin_personal", await CodigoAsync(respuesta));
        var despues = await ExpedienteAsync(expediente);
        Assert.Equal("en_revision", despues.GetProperty("estado").GetString());
        Assert.Equal(1, despues.GetProperty("version").GetInt32());
    }

    // ---------- transiciones y conflictos ----------

    [Fact]
    public async Task Una_transicion_que_el_estado_no_admite_es_409_transicion_no_permitida_y_se_audita()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);

        var respuesta = await AccionAsync(expediente, "enviar-a-aprobacion", new { versionEsperada = 1 }, _cookieDeMesa);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("transicion_no_permitida", await CodigoAsync(respuesta));
        Assert.Equal(1, await AuditoriasAsync("expediente.transicion_rechazada", expediente));
    }

    [Fact]
    public async Task Una_version_vieja_es_409_conflicto_de_estado_y_se_audita()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);

        var vieja = await AccionAsync(expediente, "tomar", new { versionEsperada = 1 }, _cookieDeResponsable);

        Assert.Equal(HttpStatusCode.Conflict, vieja.StatusCode);
        Assert.Equal("conflicto_de_estado", await CodigoAsync(vieja));
        Assert.Equal(1, await AuditoriasAsync("expediente.conflicto_de_estado", expediente));
    }

    [Fact]
    public async Task De_dos_solicitudes_simultaneas_con_la_misma_version_una_gana_y_la_otra_es_409_conflicto_de_estado()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var verificaciones = await VerificacionesAsync(expediente);
        var clave = (await ExpedienteAsync(expediente)).GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!;

        var respuestas = await Task.WhenAll(
            AccionAsync(expediente, "verificar-y-derivar", new { versionEsperada = 1, verificaciones }, _cookieDeMesa),
            AccionAsync(expediente, "observar", new { versionEsperada = 1, motivo = "Falta la firma.", requisitosObservados = new[] { clave } }, _cookieDeMesa));

        Assert.Single(respuestas, r => r.StatusCode == HttpStatusCode.OK);
        var perdedora = Assert.Single(respuestas, r => r.StatusCode != HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, perdedora.StatusCode);
        Assert.Equal("conflicto_de_estado", await CodigoAsync(perdedora));
        Assert.Equal(2, (await ExpedienteAsync(expediente)).GetProperty("version").GetInt32());
    }

    // ---------- observar, devolver y archivar ----------

    [Fact]
    public async Task Observar_suspende_el_plazo_y_archivar_antes_de_que_venza_la_subsanacion_es_409()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var clave = (await ExpedienteAsync(expediente)).GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!;

        var observado = await AccionAsync(expediente, "observar", new { versionEsperada = 1, motivo = "La solicitud no tiene firma.", requisitosObservados = new[] { clave } }, _cookieDeMesa);
        var archivar = await AccionAsync(expediente, "archivar", new { versionEsperada = 2, motivo = "No subsanó." }, _cookieDeMesa);

        Assert.Equal(HttpStatusCode.OK, observado.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(observado);
        Assert.Equal("observado", cuerpo.GetProperty("estado").GetString());
        Assert.True(cuerpo.GetProperty("plazoSuspendido").GetBoolean());
        Assert.Contains(expediente, await BandejaAsync("observados", _cookieDeMesa));
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM observaciones WHERE expediente_id = '{expediente}'"));
        Assert.Equal(1, await AuditoriasAsync("expediente.observado", expediente));
        Assert.Equal(HttpStatusCode.Conflict, archivar.StatusCode);
    }

    [Fact]
    public async Task El_expediente_observado_trae_la_observacion_vigente_y_el_plazo_de_subsanacion_y_uno_en_revision_no_la_trae()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        var enRevision = await ExpedienteAsync(expediente);
        var clave = enRevision.GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!;
        Assert.Equal(HttpStatusCode.OK,
            (await AccionAsync(expediente, "observar", new { versionEsperada = 1, motivo = "La solicitud no tiene firma.", requisitosObservados = new[] { clave } }, _cookieDeMesa)).StatusCode);

        var observado = await ExpedienteAsync(expediente);

        Assert.False(enRevision.TryGetProperty("observacion", out var sin) && sin.ValueKind != JsonValueKind.Null);
        Assert.Equal(2, enRevision.GetProperty("plazoSubsanacionDias").GetInt32());
        var observacion = observado.GetProperty("observacion");
        Assert.Equal("La solicitud no tiene firma.", observacion.GetProperty("motivo").GetString());
        Assert.Equal(["Solicitud firmada"], observacion.GetProperty("requisitos").EnumerateArray().Select(r => r.GetString()));
        Assert.True(observacion.GetProperty("subsanarHasta").GetDateTimeOffset() > _escenario.Reloj.AhoraUtc);
        Assert.False(observacion.GetProperty("vencida").GetBoolean());
        Assert.Equal(2, observado.GetProperty("plazoSubsanacionDias").GetInt32());
    }

    /// <summary>Rutas JSON de toda propiedad escrita en <c>null</c>, a cualquier nivel.</summary>
    private static List<string> PropiedadesEnNull(JsonElement elemento, string ruta = "$")
    {
        var nulas = new List<string>();
        switch (elemento.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var propiedad in elemento.EnumerateObject())
                {
                    nulas.AddRange(propiedad.Value.ValueKind == JsonValueKind.Null
                        ? [$"{ruta}.{propiedad.Name}"]
                        : PropiedadesEnNull(propiedad.Value, $"{ruta}.{propiedad.Name}"));
                }

                break;
            case JsonValueKind.Array:
                var indice = 0;
                foreach (var hijo in elemento.EnumerateArray())
                {
                    nulas.AddRange(PropiedadesEnNull(hijo, $"{ruta}[{indice++}]"));
                }

                break;
        }

        return nulas;
    }

    [Fact]
    public async Task La_bandeja_y_el_expediente_omiten_los_campos_ausentes_en_lugar_de_enviarlos_en_null()
    {
        // Enmienda 18 (T396): el contrato no declara ningún campo anulable, así que la web no espera un null.
        var expediente = await PresentarAsync(_cookieDeRosa);

        var bandeja = await EscenarioDeInvitaciones.JsonAsync(
            await _escenario.PedirAsync(HttpMethod.Get, "/gestion/bandeja?vista=en_revision", Sub, cookie: _cookieDeMesa));
        var detalle = await ExpedienteAsync(expediente);

        Assert.NotEmpty(bandeja.GetProperty("elementos").EnumerateArray());
        Assert.Empty(PropiedadesEnNull(bandeja));
        Assert.False(bandeja.TryGetProperty("resumen", out _));
        Assert.Empty(PropiedadesEnNull(detalle));
    }

    [Fact]
    public async Task Devolver_un_derivado_lo_regresa_a_revision_con_el_motivo()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        Assert.Equal(HttpStatusCode.OK, (await VerificarYDerivarAsync(expediente)).StatusCode);

        var sinMotivo = await AccionAsync(expediente, "devolver", new { versionEsperada = 2, motivo = "" }, _cookieDeResponsable);
        var devuelto = await AccionAsync(expediente, "devolver", new { versionEsperada = 2, motivo = "No es de esta área." }, _cookieDeResponsable);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinMotivo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, devuelto.StatusCode);
        Assert.Equal("en_revision", await EstadoAsync(devuelto));
        Assert.Contains(expediente, await BandejaAsync("en_revision", _cookieDeMesa));
        Assert.Equal(1, await AuditoriasAsync("expediente.devuelto", expediente));
    }

    // ---------- expediente propio (FR-240) ----------

    [Fact]
    public async Task Quien_presento_el_expediente_no_lo_ve_ni_lo_mueve_y_queda_auditado()
    {
        var cookieDeOtraMesa = await PersonalConCasillaAsync("60000006", "mesa2@ejemplo.pe");
        var expediente = await PresentarAsync(cookieDeOtraMesa);

        var ver = await ObtenerAsync(expediente, cookieDeOtraMesa);
        var mover = await AccionAsync(expediente, "observar", new { versionEsperada = 1, motivo = "Falta la firma.", requisitosObservados = RequisitoCualquiera }, cookieDeOtraMesa);

        Assert.Equal(HttpStatusCode.Forbidden, ver.StatusCode);
        Assert.Equal("expediente_propio", await CodigoAsync(ver));
        Assert.Equal(HttpStatusCode.Forbidden, mover.StatusCode);
        Assert.Equal("expediente_propio", await CodigoAsync(mover));
        Assert.Equal(2, await AuditoriasAsync("expediente.acceso_denegado_propio", expediente));
        Assert.DoesNotContain(expediente, await BandejaAsync("en_revision", cookieDeOtraMesa));
        Assert.Contains(expediente, await BandejaAsync("en_revision", _cookieDeMesa));
    }

    [Fact]
    public async Task La_persona_beneficiaria_no_ve_el_expediente_aunque_lo_presente_otra()
    {
        var expediente = await PresentarAsync(_cookieDeRosa, new
        {
            tramiteId = _tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Hijo de la mesa", dni = _mesa.Dni, situacion = "estudiante", grado = "3.º de secundaria" },
            relacion = "madre",
        });

        var ver = await ObtenerAsync(expediente, _cookieDeMesa);

        Assert.Equal(HttpStatusCode.Forbidden, ver.StatusCode);
        Assert.Equal("expediente_propio", await CodigoAsync(ver));
        Assert.Equal(1, await AuditoriasAsync("expediente.acceso_denegado_propio", expediente));
        Assert.DoesNotContain(expediente, await BandejaAsync("en_revision", _cookieDeMesa));
    }

    // ---------- hoja de ruta de solo inserción ----------

    [Fact]
    public async Task La_hoja_de_ruta_es_de_solo_insercion_para_la_aplicacion()
    {
        var expediente = await PresentarAsync(_cookieDeRosa);
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", _escenario.InstitucionA);

        var actualizar = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, $"UPDATE movimientos SET comentario = 'x' WHERE expediente_id = '{expediente}'"));
        var borrar = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, $"DELETE FROM movimientos WHERE expediente_id = '{expediente}'"));

        Assert.Equal("42501", actualizar.SqlState);
        Assert.Equal("42501", borrar.SqlState);
    }

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
