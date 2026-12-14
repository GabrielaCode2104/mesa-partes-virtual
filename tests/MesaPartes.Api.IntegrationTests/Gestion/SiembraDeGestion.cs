using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Domain.Seguridad;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Gestion;

/// <summary>
/// Apoyo de las pruebas del corte 4 (T282, T283): en una institución del escenario siembra un administrador, el horario de lunes a
/// viernes de 8:00 a 17:00, el área «Mesa de partes», una responsable de área, una persona de mesa de partes, una administrada con
/// casilla y un trámite gratuito con la ruta Mesa de partes (revisar requisitos) y el área de la responsable (atender). Los
/// expedientes se presentan por la API, así que entran en revisión.
/// </summary>
internal sealed class SiembraDeGestion
{
    public static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 documento de prueba");

    private readonly EscenarioDeInvitaciones _escenario;

    private SiembraDeGestion(EscenarioDeInvitaciones escenario, Guid institucion)
    {
        _escenario = escenario;
        Institucion = institucion;
        Subdominio = institucion == escenario.InstitucionB ? ApoyoDeAcceso.SubdominioB : ApoyoDeAcceso.SubdominioA;
    }

    public Guid Institucion { get; }

    public string Subdominio { get; }

    public Guid Tramite { get; private set; }

    public Guid AreaDeLaResponsable { get; private set; }

    /// <summary>Área de mesa de partes, el primer paso de la ruta, a la que vuelve el expediente al firmarse (T491).</summary>
    public Guid AreaDeMesa { get; private set; }

    public CuentaDePrueba Mesa { get; private set; } = null!;

    public CuentaDePrueba Responsable { get; private set; } = null!;

    public CuentaDePrueba Administrada { get; private set; } = null!;

    public string CookieDeMesa { get; private set; } = null!;

    public string CookieDeResponsable { get; private set; } = null!;

    public string CookieDeAdministrada { get; private set; } = null!;

    /// <summary>Siembra la institución; <paramref name="prefijo"/> (dos dígitos) separa los DNI y correos de cada institución.</summary>
    public static async Task<SiembraDeGestion> CrearAsync(EscenarioDeInvitaciones escenario, Guid institucion, string prefijo)
    {
        var siembra = new SiembraDeGestion(escenario, institucion);
        var administrador = await escenario.CrearCuentaAsync($"{prefijo}000001", $"admin{prefijo}@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.AdministradorDeInstitucion, institucion: institucion);
        var cookie = await escenario.SesionActivaAsync(administrador);

        var area = await escenario.PedirAsync(HttpMethod.Post, "/admin/areas", siembra.Subdominio, new { nombre = "Mesa de partes", descripcion = "Recepción" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var areaDeMesa = (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();
        siembra.AreaDeMesa = areaDeMesa;

        siembra.Responsable = await escenario.CrearCuentaAsync($"{prefijo}000002", $"responsable{prefijo}@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.ResponsableDeArea, institucion: institucion);
        siembra.AreaDeLaResponsable = await siembra.AreaDelPerfilAsync(siembra.Responsable.Id);
        siembra.Mesa = await escenario.CrearCuentaAsync($"{prefijo}000003", $"mesa{prefijo}@ejemplo.pe", conSegundoFactor: true,
            rolDePersonal: Roles.MesaDePartes, institucion: institucion);

        var tramos = Enumerable.Range(1, 5).Select(d => new { diaSemana = d, horaApertura = "08:00", horaCierre = "17:00" }).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await escenario.PedirAsync(HttpMethod.Put, "/admin/horario", siembra.Subdominio, new { tramos }, cookie)).StatusCode);
        var tramite = await escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", siembra.Subdominio, new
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
                new { areaId = siembra.AreaDeLaResponsable, accion = "aprobar_firmar" },
            },
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);
        siembra.Tramite = (await EscenarioDeInvitaciones.JsonAsync(tramite)).GetProperty("tramite").GetProperty("id").GetGuid();

        (siembra.Administrada, _) = await SiembraDePresentacion.AdministradoConCasillaAsync(escenario, institucion, $"{prefijo}123456", $"rosa{prefijo}@ejemplo.pe");
        await siembra.RenovarSesionesAsync();
        return siembra;
    }

    /// <summary>Vuelve a iniciar las sesiones, por ejemplo después de adelantar el reloj varios días.</summary>
    public async Task RenovarSesionesAsync()
    {
        CookieDeMesa = await _escenario.SesionActivaAsync(Mesa);
        CookieDeResponsable = await _escenario.SesionActivaAsync(Responsable);
        CookieDeAdministrada = await _escenario.SesionActivaAsync(Administrada);
    }

    private async Task<Guid> AreaDelPerfilAsync(Guid usuarioId)
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT area_id FROM perfiles_personal WHERE usuario_id = @u", conexion);
        comando.Parameters.AddWithValue("u", usuarioId);
        return (Guid)(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// La administrada presenta el trámite con la solicitud adjunta; devuelve el expediente. Sin <paramref name="cuerpo"/> lo
    /// presenta para sí; con él, el borrador lleva ese cuerpo (por ejemplo, una representación).
    /// </summary>
    public async Task<Guid> PresentarAsync(string? cookie = null, object? cuerpo = null)
    {
        cookie ??= CookieDeAdministrada;
        var borrador = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Subdominio,
            cuerpo ?? new { tramiteId = Tramite, paraQuien = "propio", condicionPropia = new { situacion = "exalumno", anioEgreso = 2019 } }, cookie);
        Assert.Equal(HttpStatusCode.Created, borrador.StatusCode);
        var json = await EscenarioDeInvitaciones.JsonAsync(borrador);
        var id = json.GetProperty("id").GetGuid();
        var requisito = json.GetProperty("requisitos")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await SiembraDePresentacion.SubirAsync(_escenario, Subdominio, cookie, id, requisito, Pdf)).StatusCode);
        var enviado = await SiembraDePresentacion.EnviarAsync(_escenario, Subdominio, cookie, id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, enviado.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(enviado)).GetProperty("id").GetGuid();
    }

    /// <summary><c>GET /gestion/expedientes/{id}</c> con la sesión de mesa de partes; exige 200.</summary>
    public async Task<JsonElement> ExpedienteDeGestionAsync(Guid expediente)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/expedientes/{expediente}", Subdominio, cookie: CookieDeMesa);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    public Task<HttpResponseMessage> AccionAsync(Guid expediente, string accion, object cuerpo, string? cookie = null)
        => _escenario.PedirAsync(HttpMethod.Post, $"/gestion/expedientes/{expediente}/{accion}", Subdominio, cuerpo, cookie ?? CookieDeMesa);

    /// <summary>Mesa de partes observa la solicitud con la versión vista; exige 200 y devuelve la nueva versión.</summary>
    public async Task<int> ObservarAsync(Guid expediente, string motivo = "La solicitud no tiene firma.")
    {
        var vista = await ExpedienteDeGestionAsync(expediente);
        var clave = vista.GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!;
        var respuesta = await AccionAsync(expediente, "observar",
            new { versionEsperada = vista.GetProperty("version").GetInt32(), motivo, requisitosObservados = new[] { clave } });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("version").GetInt32();
    }

    /// <summary>Mesa de partes verifica todo conforme y deriva al siguiente paso con una indicación interna; exige 200.</summary>
    public async Task VerificarYDerivarAsync(Guid expediente, string indicacion = "Atender con prioridad.")
    {
        var vista = await ExpedienteDeGestionAsync(expediente);
        var verificaciones = vista.GetProperty("requisitosAVerificar").EnumerateArray()
            .Select(r => new { clave = r.GetProperty("clave").GetString(), conforme = true }).ToArray();
        var respuesta = await AccionAsync(expediente, "verificar-y-derivar",
            new { versionEsperada = vista.GetProperty("version").GetInt32(), verificaciones, indicacion });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    /// <summary>
    /// <c>POST /expedientes/{id}/adjuntos</c>: el administrado sube un documento corregido. Sin <paramref name="requisitoId"/> lo
    /// sube para el primer requisito a verificar, el que observa <see cref="ObservarAsync"/> (enmienda 19, T399).
    /// </summary>
    public async Task<HttpResponseMessage> SubirCorreccionAsync(Guid expediente, string cookie, byte[]? contenido = null, Guid? requisitoId = null)
    {
        var requisito = requisitoId ?? Guid.Parse(
            (await ExpedienteDeGestionAsync(expediente)).GetProperty("requisitosAVerificar")[0].GetProperty("clave").GetString()!);
        var archivo = new ByteArrayContent(contenido ?? Pdf);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var formulario = new MultipartFormDataContent
        {
            { archivo, "archivo", "solicitud-corregida.pdf" },
            { new StringContent(requisito.ToString()), "requisitoId" },
        };
        return await SiembraDePresentacion.PedirConContenidoAsync(
            _escenario, HttpMethod.Post, $"/expedientes/{expediente}/adjuntos", Subdominio, formulario, cookie);
    }

    /// <summary><c>POST /expedientes/{id}/subsanar</c> con los documentos corregidos.</summary>
    public Task<HttpResponseMessage> SubsanarAsync(Guid expediente, string cookie, params Guid[] adjuntos)
        => _escenario.PedirAsync(HttpMethod.Post, $"/expedientes/{expediente}/subsanar", Subdominio,
            new { adjuntoIds = adjuntos, comentario = "Adjunto la solicitud firmada." }, cookie);

    /// <summary>Sube una corrección y subsana con ella; exige 201 y 200 y devuelve el seguimiento.</summary>
    public async Task<JsonElement> SubsanarConUnaCorreccionAsync(Guid expediente)
    {
        var subida = await SubirCorreccionAsync(expediente, CookieDeAdministrada);
        Assert.Equal(HttpStatusCode.Created, subida.StatusCode);
        var adjunto = (await EscenarioDeInvitaciones.JsonAsync(subida)).GetProperty("id").GetGuid();
        var subsanado = await SubsanarAsync(expediente, CookieDeAdministrada, adjunto);
        Assert.Equal(HttpStatusCode.OK, subsanado.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(subsanado);
    }

    /// <summary>
    /// Lleva un expediente presentado hasta «para aprobación» (corte 5, T298): mesa de partes deriva al área de la responsable, ella
    /// lo toma, adjunta <paramref name="respuesta"/> como documento de respuesta y lo envía a aprobación. Devuelve la versión.
    /// </summary>
    public async Task<int> ParaAprobacionAsync(Guid expediente, byte[]? respuesta = null)
    {
        await VerificarYDerivarAsync(expediente);
        var tomado = await AccionAsync(expediente, "tomar", new { versionEsperada = 2 }, CookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, tomado.StatusCode);

        var archivo = new ByteArrayContent(respuesta ?? PdfDePrueba.Certificado);
        archivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var formulario = new MultipartFormDataContent { { archivo, "archivo", "respuesta.pdf" }, { new StringContent("3"), "versionEsperada" } };
        var adjunto = await SiembraDePresentacion.PedirConContenidoAsync(
            _escenario, HttpMethod.Post, $"/gestion/expedientes/{expediente}/respuesta", Subdominio, formulario, CookieDeResponsable);
        Assert.Equal(HttpStatusCode.Created, adjunto.StatusCode);

        var enviado = await AccionAsync(expediente, "enviar-a-aprobacion", new { versionEsperada = 3 }, CookieDeResponsable);
        Assert.Equal(HttpStatusCode.OK, enviado.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(enviado)).GetProperty("version").GetInt32();
    }

    /// <summary>
    /// Lleva un expediente presentado hasta «resuelto» (enmienda 23, T443): lo deja para aprobación con <paramref name="respuesta"/>
    /// y el director de <paramref name="cookieDeDirector"/> lo aprueba o lo deniega con <paramref name="motivo"/>. Devuelve la versión.
    /// </summary>
    public async Task<int> ResueltoAsync(
        Guid expediente, string cookieDeDirector, byte[]? respuesta = null, string resultado = "aprobado", string? motivo = null)
    {
        var version = await ParaAprobacionAsync(expediente, respuesta);
        var resuelto = await AccionAsync(expediente, "resolver", new { versionEsperada = version, resultado, motivo }, cookieDeDirector);
        Assert.Equal(HttpStatusCode.OK, resuelto.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(resuelto)).GetProperty("version").GetInt32();
    }

    /// <summary>Ids de una vista de bandeja con la cookie indicada (mesa de partes por defecto); exige 200.</summary>
    public async Task<List<Guid>> BandejaAsync(string vista, string? cookie = null)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, $"/gestion/bandeja?vista={vista}", Subdominio, cookie: cookie ?? CookieDeMesa);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return [.. (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("elementos").EnumerateArray().Select(e => e.GetProperty("id").GetGuid())];
    }
}
