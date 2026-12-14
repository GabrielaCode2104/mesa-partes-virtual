using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Horario;

/// <summary>
/// T222 (FR-264, FR-260, R-215): una institución con al menos un trámite activo no puede quedarse sin horario de atención.
/// La API responde 409 <c>horario_con_tramites_activos</c> con la lista (hasta 20) y el total, no cambia nada y audita el rechazo;
/// la carrera entre activar un trámite y vaciar el horario termina de forma consistente. Fallan hasta que T226, T228 y T229
/// implementen la enmienda al horario del módulo 1.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class HorarioConTramitesActivosTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private static readonly object HorarioNormal = new { tramos = new[] { new { diaSemana = 1, horaApertura = "08:00", horaCierre = "13:00" } } };
    private static readonly object HorarioVacio = new { tramos = Array.Empty<object>() };

    private EscenarioDeInvitaciones _escenario = null!;
    private string _cookie = null!;
    private Guid _area;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);
        (_cookie, _area) = await PrepararAsync(ApoyoDeAcceso.SubdominioA, null, "60000001", "a@ejemplo.pe");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Vaciar_el_horario_con_tramites_activos_responde_409_con_la_lista_el_total_y_no_cambia_nada()
    {
        await CrearActivoAsync("Constancia de estudios");
        await CrearActivoAsync("Traslado");
        var antes = await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos");

        var respuesta = await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("horario_con_tramites_activos", cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(2, cuerpo.GetProperty("totalTramitesActivos").GetInt32());
        Assert.Equal(
            ["Constancia de estudios", "Traslado"],
            cuerpo.GetProperty("tramitesActivos").EnumerateArray().Select(t => t.GetProperty("nombre").GetString()).Order(StringComparer.Ordinal));
        Assert.All(cuerpo.GetProperty("tramitesActivos").EnumerateArray(), t => Assert.NotEqual(Guid.Empty, t.GetProperty("id").GetGuid()));
        Assert.Equal(antes, await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos"));
    }

    [Fact]
    public async Task El_rechazo_queda_en_la_auditoria_con_el_motivo_y_sin_marcar_un_horario_actualizado()
    {
        await CrearActivoAsync("Constancia de estudios");
        var actualizadosAntes = await _escenario.EventosDeAuditoriaAsync("horario.actualizado");

        await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio);

        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("horario.actualizacion_rechazada"));
        Assert.Equal(actualizadosAntes, await _escenario.EventosDeAuditoriaAsync("horario.actualizado"));
        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM auditoria WHERE accion = 'horario.actualizacion_rechazada' AND resultado = 'fallo' " +
            "AND motivo = 'horario_con_tramites_activos'"));
    }

    [Fact]
    public async Task La_lista_trae_como_maximo_20_tramites_y_el_total_los_cuenta_todos()
    {
        for (var i = 1; i <= 22; i++)
        {
            await CrearActivoAsync($"Trámite {i:00}");
        }

        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio));

        Assert.Equal(22, cuerpo.GetProperty("totalTramitesActivos").GetInt32());
        Assert.Equal(20, cuerpo.GetProperty("tramitesActivos").GetArrayLength());
    }

    [Fact]
    public async Task Un_tramite_inactivo_no_impide_vaciar_el_horario_y_una_vez_desactivados_todos_se_puede()
    {
        var id = await CrearActivoAsync("Constancia de estudios");
        await CrearAsync("Borrador sin activar");

        Assert.Equal(HttpStatusCode.Conflict, (await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio)).StatusCode);
        await PedirAsync(HttpMethod.Post, $"/admin/tramites/{id}/desactivar");
        var vaciado = await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio);

        Assert.Equal(HttpStatusCode.OK, vaciado.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos"));
    }

    [Fact]
    public async Task Cambiar_el_horario_a_otro_con_tramos_no_se_consulta_ni_se_rechaza()
    {
        await CrearActivoAsync("Constancia de estudios");

        var respuesta = await PedirAsync(HttpMethod.Put, "/admin/horario", new { tramos = new[] { new { diaSemana = 2, horaApertura = "09:00", horaCierre = "12:00" } } });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("horario.actualizacion_rechazada"));
    }

    [Fact]
    public async Task Los_tramites_activos_de_otra_institucion_ni_aparecen_en_la_lista_ni_impiden_vaciar_el_horario()
    {
        var (cookieB, areaB) = await PrepararAsync(ApoyoDeAcceso.SubdominioB, _escenario.InstitucionB, "60000002", "b@ejemplo.pe");
        await CrearActivoEnAsync(ApoyoDeAcceso.SubdominioB, cookieB, areaB, "Trámite de B");

        var deA = await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio);

        Assert.Equal(HttpStatusCode.OK, deA.StatusCode); // A no tiene trámites activos: lo de B no cuenta

        await CrearActivoAsync("Constancia de A", conHorario: true);
        var conflicto = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio));
        Assert.Equal(1, conflicto.GetProperty("totalTramitesActivos").GetInt32());
        Assert.DoesNotContain("Trámite de B", conflicto.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_carrera_entre_activar_un_tramite_y_vaciar_el_horario_nunca_deja_un_tramite_activo_sin_horario()
    {
        for (var ronda = 1; ronda <= 5; ronda++)
        {
            await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioNormal);
            var id = await CrearAsync($"Carrera {ronda}");

            var activar = PedirAsync(HttpMethod.Post, $"/admin/tramites/{id}/activar");
            var vaciar = PedirAsync(HttpMethod.Put, "/admin/horario", HorarioVacio);
            var respuestas = await Task.WhenAll(activar, vaciar);

            // Cada ronda tiene un solo resultado posible por orden de llegada: o se activa y el vaciado se rechaza, o se vacía y la
            // activación se rechaza. Nunca los dos con éxito, ni los dos rechazados.
            var seActivo = respuestas[0].StatusCode == HttpStatusCode.OK;
            var seVacio = respuestas[1].StatusCode == HttpStatusCode.OK;
            Assert.NotEqual(seActivo, seVacio);

            var activos = await _escenario.ContarAsync("SELECT count(*) FROM tramites WHERE activo");
            var tramos = await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos");
            Assert.True(activos == 0 || tramos > 0, $"Ronda {ronda}: {activos} trámites activos con {tramos} tramos de horario.");
        }
    }

    // ---------- ayudantes ----------

    private async Task<(string Cookie, Guid Area)> PrepararAsync(string subdominio, Guid? institucion, string dni, string correo)
    {
        var cuenta = await _escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: institucion);
        var cookie = await _escenario.SesionActivaAsync(cuenta);
        var area = await _escenario.PedirAsync(HttpMethod.Post, "/admin/areas", subdominio, new { nombre = "Secretaría", descripcion = "Atención" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var horario = await _escenario.PedirAsync(HttpMethod.Put, "/admin/horario", subdominio, HorarioNormal, cookie);
        Assert.Equal(HttpStatusCode.OK, horario.StatusCode);
        return (cookie, (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid());
    }

    private static object Entrada(Guid area, string nombre, bool activo) => new
    {
        nombre,
        descripcion = "Documento de prueba.",
        costo = "15.00",
        plazoDiasHabiles = 3,
        areaId = area,
        activo,
        requisitos = new[] { new { texto = "Partida de nacimiento", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Partida", condicion = "siempre" } },
        ruta = new[] { new { areaId = area, accion = "revisar_visto_bueno" } },
    };

    private async Task<Guid> CrearAsync(string nombre)
    {
        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", Entrada(_area, nombre, activo: false));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("tramite").GetProperty("id").GetGuid();
    }

    private async Task<Guid> CrearActivoAsync(string nombre, bool conHorario = false)
    {
        if (conHorario)
        {
            await PedirAsync(HttpMethod.Put, "/admin/horario", HorarioNormal);
        }

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/tramites", Entrada(_area, nombre, activo: true));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("tramite").GetProperty("id").GetGuid();
    }

    private async Task CrearActivoEnAsync(string subdominio, string cookie, Guid area, string nombre)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", subdominio, Entrada(area, nombre, activo: true), cookie);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
    }

    private Task<HttpResponseMessage> PedirAsync(HttpMethod metodo, string ruta, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeAcceso.SubdominioA, cuerpo, _cookie);
}
