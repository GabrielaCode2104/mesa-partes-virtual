using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Presentacion;
using MesaPartes.Api.IntegrationTests.Soporte;

namespace MesaPartes.Api.IntegrationTests.Expedientes;

/// <summary>
/// T244 (FR-215, FR-233, FR-244): mis expedientes, seguimiento y constancias. El administrado ve solo lo suyo, un resumen sin
/// comentarios internos ni personal, y constancias sin datos personales. Fallan hasta que T249 y T252 creen los casos de uso y
/// los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed partial class MisExpedientesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Sub = ApoyoDeAcceso.SubdominioA;
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 solicitud");

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private string _cookie = null!;
    private string _cookieDeOtro = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        (_tramite, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(_escenario, Sub, null, "60000001", "admin@ejemplo.pe");
        (_, _cookie) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40123456", "rosa@ejemplo.pe");
        (_, _cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40888888", "otro@ejemplo.pe");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    /// <summary>Presenta por la API: para mí o, con <paramref name="estudiante"/>, como madre de ese estudiante.</summary>
    private async Task<JsonElement> PresentarAsync(string cookie, string? estudiante = null)
    {
        object cuerpo = estudiante is null
            ? new { tramiteId = _tramite, paraQuien = "propio", condicionPropia = new { situacion = "exalumno", anioEgreso = 2019 } }
            : new
            {
                tramiteId = _tramite,
                paraQuien = "representacion",
                beneficiario = new { nombres = estudiante, dni = "71234567", situacion = "estudiante", grado = "3.º de secundaria" },
                relacion = "madre",
            };
        var borrador = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub, cuerpo, cookie));
        var id = borrador.GetProperty("id").GetGuid();
        var requisito = borrador.GetProperty("requisitos")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await SiembraDePresentacion.SubirAsync(_escenario, Sub, cookie, id, requisito, Pdf)).StatusCode);
        var envio = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, cookie, id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Created, envio.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(envio);
    }

    private async Task<(HttpStatusCode Estado, JsonElement Cuerpo, string Texto)> LeerAsync(string ruta, string cookie)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: cookie);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return (respuesta.StatusCode, respuesta.IsSuccessStatusCode ? JsonDocument.Parse(texto).RootElement.Clone() : default, texto);
    }

    [Fact]
    public async Task Mis_expedientes_lista_solo_los_del_solicitante_con_el_estado_en_lenguaje_simple()
    {
        await PresentarAsync(_cookie);
        await PresentarAsync(_cookie, estudiante: "Luis Quispe Ramos");
        await PresentarAsync(_cookieDeOtro);

        var (estado, cuerpo, _) = await LeerAsync("/expedientes", _cookie);

        Assert.Equal(HttpStatusCode.OK, estado);
        Assert.Equal(2, cuerpo.GetProperty("total").GetInt32());
        var expedientes = cuerpo.GetProperty("expedientes").EnumerateArray().ToList();
        Assert.Equal(["2026-000002", "2026-000001"], expedientes.Select(e => e.GetProperty("numero").GetString())); // el más reciente primero
        Assert.All(expedientes, e =>
        {
            Assert.Equal("Constancia de estudios", e.GetProperty("tramite").GetString());
            Assert.Equal("en_revision", e.GetProperty("estado").GetString());
            Assert.False(string.IsNullOrWhiteSpace(e.GetProperty("nota").GetString()));
        });
        Assert.Equal("Luis Quispe Ramos", expedientes[0].GetProperty("paraBeneficiario").GetString());
        Assert.False(expedientes[1].TryGetProperty("paraBeneficiario", out var propio) && propio.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task El_seguimiento_muestra_plazo_y_avance_sin_comentarios_internos_ni_personal()
    {
        var presentado = await PresentarAsync(_cookie);
        var id = presentado.GetProperty("id").GetGuid();

        var (estado, cuerpo, texto) = await LeerAsync($"/expedientes/{id}", _cookie);

        Assert.Equal(HttpStatusCode.OK, estado);
        Assert.Equal("2026-000001", cuerpo.GetProperty("numero").GetString());
        Assert.Equal(_escenario.Reloj.AhoraUtc, cuerpo.GetProperty("presentadoEn").GetDateTimeOffset());
        Assert.True(cuerpo.GetProperty("venceEn").GetDateTimeOffset() > _escenario.Reloj.AhoraUtc);
        Assert.NotEmpty(cuerpo.GetProperty("avance").EnumerateArray());
        Assert.Contains(cuerpo.GetProperty("avance").EnumerateArray(), p => p.GetProperty("estado").GetString() == "actual");
        Assert.DoesNotContain("comentario", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("actor", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("personaAsignada", texto, StringComparison.OrdinalIgnoreCase);
        // T368 (enmienda 9, FR-282): un trámite gratuito declara su costo en cero y no debe pagarse.
        Assert.Equal("0.00", cuerpo.GetProperty("costo").GetString());
        Assert.False(cuerpo.GetProperty("debePagar").GetBoolean());
    }

    [Fact]
    public async Task El_expediente_de_otro_administrado_o_de_otra_institucion_es_404()
    {
        var id = (await PresentarAsync(_cookie)).GetProperty("id").GetGuid();
        var (tramiteB, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(
            _escenario, ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "adminb@ejemplo.pe");
        var (_, cookieB) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionB, "40777777", "b@ejemplo.pe");
        _ = tramiteB;

        var (deOtro, _, _) = await LeerAsync($"/expedientes/{id}", _cookieDeOtro);
        var constanciasDeOtro = await LeerAsync($"/expedientes/{id}/constancias", _cookieDeOtro);
        var deOtraInstitucion = await _escenario.PedirAsync(HttpMethod.Get, $"/expedientes/{id}", ApoyoDeAcceso.SubdominioB, cookie: cookieB);

        Assert.Equal(HttpStatusCode.NotFound, deOtro);
        Assert.Equal(HttpStatusCode.NotFound, constanciasDeOtro.Estado);
        Assert.Equal(HttpStatusCode.NotFound, deOtraInstitucion.StatusCode);
    }

    [Fact]
    public async Task La_constancia_de_presentacion_tiene_numero_institucion_tramite_codigo_y_huella_sin_datos_personales()
    {
        var presentado = await PresentarAsync(_cookie, estudiante: "Luis Quispe Ramos");
        var id = presentado.GetProperty("id").GetGuid();

        var (estado, lista, _) = await LeerAsync($"/expedientes/{id}/constancias", _cookie);
        var constancia = Assert.Single(lista.GetProperty("constancias").EnumerateArray().ToList());
        var constanciaId = constancia.GetProperty("id").GetGuid();
        var (estadoDeUna, una, texto) = await LeerAsync($"/constancias/{constanciaId}", _cookie);
        var (deOtro, _, _) = await LeerAsync($"/constancias/{constanciaId}", _cookieDeOtro);

        Assert.Equal(HttpStatusCode.OK, estado);
        Assert.Equal(presentado.GetProperty("constanciaId").GetGuid(), constanciaId);
        Assert.Equal(HttpStatusCode.OK, estadoDeUna);
        Assert.Equal("presentacion", una.GetProperty("tipo").GetString());
        Assert.Equal("2026-000001", una.GetProperty("numeroExpediente").GetString());
        Assert.Equal("Colegio Los Andes", una.GetProperty("institucion").GetString());
        Assert.Equal("Constancia de estudios", una.GetProperty("detalle").GetString());
        Assert.Matches(CodigoDeConstancia(), una.GetProperty("codigo").GetString()!);
        Assert.Matches(Huella(), una.GetProperty("huella").GetString()!);
        Assert.DoesNotContain("Luis", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("71234567", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("40123456", texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, deOtro);
    }

    /// <summary>
    /// T254 (FR-016, FR-212, R-212): la casilla cuenta las solicitudes y los documentos (constancias) del titular, nunca los de otro;
    /// las notificaciones siguen en cero hasta que el corte 5 deposite respuestas.
    /// </summary>
    [Fact]
    public async Task La_casilla_cuenta_las_solicitudes_y_los_documentos_del_titular()
    {
        await PresentarAsync(_cookie);
        await PresentarAsync(_cookie, estudiante: "Luis Quispe Ramos");
        await PresentarAsync(_cookieDeOtro);

        var (estado, cuerpo, _) = await LeerAsync("/casilla", _cookie);

        Assert.Equal(HttpStatusCode.OK, estado);
        var contadores = cuerpo.GetProperty("contadores");
        Assert.Equal(2, contadores.GetProperty("solicitudes").GetInt32());
        Assert.Equal(2, contadores.GetProperty("documentos").GetInt32());
        Assert.Equal(0, contadores.GetProperty("notificaciones").GetInt32());
    }

    /// <summary>
    /// T366 (enmienda 9, FR-280): la pestaña Documentos lista las constancias del titular, de la más reciente a la más antigua,
    /// con el enlace a su expediente; su total es el contador <c>documentos</c> y nunca trae las de otro ni las de otra institución.
    /// </summary>
    [Fact]
    public async Task Mis_constancias_son_las_del_titular_de_la_mas_reciente_a_la_mas_antigua_y_suman_el_contador()
    {
        var primero = (await PresentarAsync(_cookie)).GetProperty("id").GetGuid();
        _escenario.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        var segundo = (await PresentarAsync(_cookie, estudiante: "Luis Quispe Ramos")).GetProperty("id").GetGuid();
        await PresentarAsync(_cookieDeOtro);
        var (_, cookieB) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionB, "40123456", "rosa-b@ejemplo.pe");

        var (estado, cuerpo, texto) = await LeerAsync("/casilla/constancias", _cookie);
        var (_, casilla, _) = await LeerAsync("/casilla", _cookie);
        var deOtraInstitucion = await _escenario.PedirAsync(HttpMethod.Get, "/casilla/constancias", ApoyoDeAcceso.SubdominioB, cookie: cookieB);

        Assert.Equal(HttpStatusCode.OK, estado);
        var constancias = cuerpo.GetProperty("constancias").EnumerateArray().ToList();
        Assert.Equal(casilla.GetProperty("contadores").GetProperty("documentos").GetInt32(), constancias.Count);
        Assert.Equal([segundo, primero], constancias.Select(c => c.GetProperty("expedienteId").GetGuid()));
        Assert.All(constancias, c => Assert.Equal("presentacion", c.GetProperty("tipo").GetString()));
        Assert.Equal("2026-000002", constancias[0].GetProperty("numeroExpediente").GetString());
        Assert.DoesNotContain("Luis", texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, deOtraInstitucion.StatusCode);
        Assert.Empty((await EscenarioDeInvitaciones.JsonAsync(deOtraInstitucion)).GetProperty("constancias").EnumerateArray());
    }

    [GeneratedRegex("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$")]
    private static partial Regex CodigoDeConstancia();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Huella();
}
