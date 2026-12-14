using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Tramites;

/// <summary>
/// T220 (FR-201 a FR-206, FR-205): los endpoints del catálogo de trámites con la API real y PostgreSQL real: el público sin
/// sesión (solo activos, sin la ruta, sin trámites de otra institución) y la administración con permisos por rol, nombre
/// duplicado, validación y advertencias. Fallan hasta que T229 cree los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class TramitesEndpointsTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniAdministrador = "60000001";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- público ----------

    [Fact]
    public async Task Sin_sesion_y_sin_tramites_el_catalogo_publico_responde_200_con_la_lista_vacia()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(0, (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("tramites").GetArrayLength());
    }

    [Fact]
    public async Task El_catalogo_publico_muestra_solo_los_activos_sin_la_ruta_y_el_detalle_de_un_inactivo_es_404()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var activo = await CrearAsync(cookie, Entrada(area, "Constancia de estudios", activo: true));
        var inactivo = await CrearAsync(cookie, Entrada(area, "Traslado"));

        var lista = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA));
        var detalle = await _escenario.PedirAsync(HttpMethod.Get, $"/tramites/{activo}", ApoyoDeAcceso.SubdominioA);
        var detalleInactivo = await _escenario.PedirAsync(HttpMethod.Get, $"/tramites/{inactivo}", ApoyoDeAcceso.SubdominioA);

        var tramite = Assert.Single(lista.GetProperty("tramites").EnumerateArray());
        Assert.Equal("Constancia de estudios", tramite.GetProperty("nombre").GetString());
        Assert.Equal("15.00", tramite.GetProperty("costo").GetString());
        Assert.Equal("Secretaría", tramite.GetProperty("area").GetString());
        Assert.False(tramite.TryGetProperty("ruta", out _));
        Assert.Equal(HttpStatusCode.OK, detalle.StatusCode);
        Assert.Equal(1, (await EscenarioDeInvitaciones.JsonAsync(detalle)).GetProperty("requisitos").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, detalleInactivo.StatusCode);
    }

    [Fact]
    public async Task El_catalogo_de_una_institucion_no_muestra_los_tramites_de_otra()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var creado = await CrearAsync(cookie, Entrada(area, "Constancia de estudios", activo: true));

        var listaDeB = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioB));
        var detalleDeB = await _escenario.PedirAsync(HttpMethod.Get, $"/tramites/{creado}", ApoyoDeAcceso.SubdominioB);

        Assert.Equal(0, listaDeB.GetProperty("tramites").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, detalleDeB.StatusCode);
    }

    // ---------- administración ----------

    [Fact]
    public async Task El_administrador_crea_un_tramite_inactivo_con_su_version_y_queda_auditado()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, Entrada(area, "Constancia de estudios"));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        var tramite = cuerpo.GetProperty("tramite");
        Assert.False(tramite.GetProperty("activo").GetBoolean());
        Assert.Equal(1, tramite.GetProperty("version").GetInt32());
        Assert.Equal(0, cuerpo.GetProperty("advertencias").GetArrayLength());
        Assert.Equal(1, tramite.GetProperty("ruta").GetArrayLength());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("tramite.creado"));
    }

    [Fact]
    public async Task Un_requisito_que_menciona_el_dni_se_guarda_y_responde_la_advertencia_con_su_indice()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var entrada = Entrada(area, "Matrícula", requisitos: [Requisito("Partida de nacimiento"), Requisito("Copia del DNI del padre")]);

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, entrada);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var advertencia = Assert.Single((await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("advertencias").EnumerateArray());
        Assert.Equal("requisito_menciona_dni", advertencia.GetProperty("codigo").GetString());
        Assert.Equal(2, advertencia.GetProperty("requisitoIndice").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(advertencia.GetProperty("mensaje").GetString()));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("tramite.advertencia_dni"));
    }

    [Fact]
    public async Task Un_nombre_repetido_sin_distinguir_mayusculas_responde_409()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        await CrearAsync(cookie, Entrada(area, "Constancia de estudios"));

        var repetido = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, Entrada(area, "CONSTANCIA DE ESTUDIOS"));

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("tramite_duplicado", (await EscenarioDeInvitaciones.JsonAsync(repetido)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Los_datos_invalidos_responden_422_con_el_campo_y_el_codigo_sin_el_valor_enviado()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var invalida = new { nombre = "ab", descripcion = "x", costo = "-5.00", plazoDiasHabiles = 0, areaId = area, activo = false, requisitos = Array.Empty<object>(), ruta = Array.Empty<object>() };

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, invalida);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("validacion", cuerpo.GetProperty("codigo").GetString());
        var errores = cuerpo.GetProperty("errores").EnumerateArray().ToList();
        Assert.Contains(errores, e => e.GetProperty("campo").GetString()!.Contains("ombre", StringComparison.Ordinal));
        Assert.Contains(errores, e => e.GetProperty("codigo").GetString() == "sin_requisitos");
        Assert.DoesNotContain("-5.00", cuerpo.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_area_de_otra_institucion_o_inexistente_responde_422_area_invalida()
    {
        var (cookie, _) = await AdministradorConAreaYHorarioAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, Entrada(Guid.NewGuid(), "Constancia"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("area_invalida", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Los_requisitos_salen_en_el_orden_que_definio_la_institucion_tambien_despues_de_editarlos()
    {
        // T356 (FR-202, FR-205, enmienda 7): ni en orden alfabético ni en el que devuelva la base, sino en el definido.
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var id = await CrearAsync(cookie, Entrada(area, "Traslado", activo: true,
            requisitos: [Requisito("Solicitud dirigida al director"), Requisito("Carta poder simple"), Requisito("Declaración de no tener deuda")]));
        string[] reordenados = ["Partida de nacimiento", "Solicitud dirigida al director", "Carta poder simple", "Boleta de notas"];

        var editado = await PedirAsync(HttpMethod.Put, $"/admin/tramites/{id}", cookie,
            Entrada(area, "Traslado", requisitos: [.. reordenados.Select(texto => Requisito(texto))]));
        var publico = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, $"/tramites/{id}", ApoyoDeAcceso.SubdominioA));
        var admin = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, $"/admin/tramites/{id}", cookie));

        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        Assert.Equal(reordenados, publico.GetProperty("requisitos").EnumerateArray().Select(r => r.GetProperty("texto").GetString()));
        Assert.Equal(reordenados, admin.GetProperty("requisitos").EnumerateArray().Select(r => r.GetProperty("texto").GetString()));
    }

    [Fact]
    public async Task Editar_sube_la_version_y_el_cambio_no_toca_el_estado_activo()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var id = await CrearAsync(cookie, Entrada(area, "Constancia de estudios", activo: true));

        var editado = await PedirAsync(HttpMethod.Put, $"/admin/tramites/{id}", cookie, Entrada(area, "Constancia de estudios", costo: "20.00"));
        var leido = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, $"/admin/tramites/{id}", cookie));

        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        Assert.Equal("20.00", leido.GetProperty("costo").GetString());
        Assert.True(leido.GetProperty("activo").GetBoolean());
        Assert.Equal(3, leido.GetProperty("version").GetInt32()); // 1 al crear, 2 al activar al crearlo, 3 al editar
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("tramite.editado"));
    }

    [Fact]
    public async Task Activar_y_desactivar_cambian_el_catalogo_publico_y_se_auditan()
    {
        var (cookie, area) = await AdministradorConAreaYHorarioAsync();
        var id = await CrearAsync(cookie, Entrada(area, "Constancia de estudios"));

        var activado = await PedirAsync(HttpMethod.Post, $"/admin/tramites/{id}/activar", cookie);
        var publicoActivo = (await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA))).GetProperty("tramites").GetArrayLength();
        var desactivado = await PedirAsync(HttpMethod.Post, $"/admin/tramites/{id}/desactivar", cookie);
        var publicoInactivo = (await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA))).GetProperty("tramites").GetArrayLength();

        Assert.Equal(HttpStatusCode.OK, activado.StatusCode);
        Assert.Equal(HttpStatusCode.OK, desactivado.StatusCode);
        Assert.Equal(1, publicoActivo);
        Assert.Equal(0, publicoInactivo);
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("tramite.activado"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("tramite.desactivado"));
    }

    [Fact]
    public async Task Activar_sin_horario_responde_409_horario_requerido()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie);
        var id = await CrearAsync(cookie, Entrada(area, "Constancia de estudios"));

        var respuesta = await PedirAsync(HttpMethod.Post, $"/admin/tramites/{id}/activar", cookie);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("horario_requerido", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task La_semilla_carga_cinco_tramites_y_el_horario_de_demostracion_y_la_segunda_vez_no_crea_nada()
    {
        var cookie = await SesionDeAdministradorAsync();

        var primera = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Post, "/admin/tramites/semilla", cookie));
        var segunda = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Post, "/admin/tramites/semilla", cookie));
        var publico = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA));

        Assert.Equal(5, primera.GetProperty("tramitesCreados").GetInt32());
        Assert.True(primera.GetProperty("horarioDeDemostracionCreado").GetBoolean());
        Assert.Equal(0, segunda.GetProperty("tramitesCreados").GetInt32());
        Assert.False(segunda.GetProperty("horarioDeDemostracionCreado").GetBoolean());
        Assert.Equal(5, publico.GetProperty("tramites").GetArrayLength());
        Assert.Equal(10, await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos"));
    }

    [Fact]
    public async Task La_configuracion_vale_2_y_0_por_defecto_se_actualiza_y_rechaza_valores_fuera_de_limites()
    {
        var cookie = await SesionDeAdministradorAsync();

        var inicial = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/configuracion-tramites", cookie));
        var guardada = await PedirAsync(HttpMethod.Put, "/admin/configuracion-tramites", cookie, new { plazoSubsanacionDias = 4, umbralPorVencerDias = 1 });
        var leida = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/configuracion-tramites", cookie));
        var invalida = await PedirAsync(HttpMethod.Put, "/admin/configuracion-tramites", cookie, new { plazoSubsanacionDias = 11, umbralPorVencerDias = 0 });

        Assert.Equal(2, inicial.GetProperty("plazoSubsanacionDias").GetInt32());
        Assert.Equal(0, inicial.GetProperty("umbralPorVencerDias").GetInt32());
        Assert.Equal(HttpStatusCode.OK, guardada.StatusCode);
        Assert.Equal(4, leida.GetProperty("plazoSubsanacionDias").GetInt32());
        Assert.Equal(1, leida.GetProperty("umbralPorVencerDias").GetInt32());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.StatusCode);
    }

    // ---------- permisos ----------

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.Administrado)]
    public async Task Solo_el_administrador_de_la_institucion_gestiona_el_catalogo(string rol)
    {
        var cuenta = rol == Roles.Administrado
            ? await _escenario.CrearCuentaAsync("60000020", "adm@ejemplo.pe")
            : await _escenario.CrearCuentaAsync("60000020", "personal@ejemplo.pe", conSegundoFactor: true, rolDePersonal: rol);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var lista = await PedirAsync(HttpMethod.Get, "/admin/tramites", cookie);
        var crear = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, Entrada(Guid.NewGuid(), "Constancia"));
        var semilla = await PedirAsync(HttpMethod.Post, "/admin/tramites/semilla", cookie);
        var configuracion = await PedirAsync(HttpMethod.Put, "/admin/configuracion-tramites", cookie, new { plazoSubsanacionDias = 3, umbralPorVencerDias = 0 });

        Assert.All(new[] { lista, crear, semilla, configuracion }, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM tramites"));
    }

    [Fact]
    public async Task Sin_sesion_la_administracion_responde_401_pero_el_catalogo_publico_no_lo_necesita()
    {
        var admin = await _escenario.PedirAsync(HttpMethod.Get, "/admin/tramites", ApoyoDeAcceso.SubdominioA);
        var publico = await _escenario.PedirAsync(HttpMethod.Get, "/tramites", ApoyoDeAcceso.SubdominioA);

        Assert.Equal(HttpStatusCode.Unauthorized, admin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publico.StatusCode);
    }

    // ---------- ayudantes ----------

    private static object Requisito(string texto, string condicion = "siempre")
        => new { texto, obligatorio = true, modalidad = "adjuntar", nombreDocumento = texto.Length > 60 ? texto[..60] : texto, condicion };

    private static object Entrada(Guid area, string nombre, string costo = "15.00", bool activo = false, object[]? requisitos = null)
        => new
        {
            nombre,
            descripcion = "Documento que acredita los estudios del alumno.",
            costo,
            plazoDiasHabiles = 3,
            areaId = area,
            activo,
            requisitos = requisitos ?? [Requisito("Partida de nacimiento del estudiante")],
            ruta = new[] { new { areaId = area, accion = "revisar_visto_bueno" } },
        };

    private async Task<string> SesionDeAdministradorAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return await _escenario.SesionActivaAsync(administrador);
    }

    private async Task<Guid> CrearAreaAsync(string cookie)
    {
        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre = "Secretaría", descripcion = "Atención académica" });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("id").GetGuid();
    }

    /// <summary>Sesión de administrador, un área y un horario de atención: lo mínimo para activar trámites.</summary>
    private async Task<(string Cookie, Guid Area)> AdministradorConAreaYHorarioAsync()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie);
        var horario = await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos = new[] { new { diaSemana = 1, horaApertura = "08:00", horaCierre = "13:00" } } });
        Assert.Equal(HttpStatusCode.OK, horario.StatusCode);
        return (cookie, area);
    }

    private async Task<Guid> CrearAsync(string cookie, object entrada)
    {
        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", cookie, entrada);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("tramite").GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> PedirAsync(HttpMethod metodo, string ruta, string cookie, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeAcceso.SubdominioA, cuerpo, cookie);
}
