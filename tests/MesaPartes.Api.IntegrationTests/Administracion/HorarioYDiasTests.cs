using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Administracion;

/// <summary>
/// T120 (FR-030, FR-031, FR-036), escenarios 3 y 4 de la historia 5 con la API real y PostgreSQL real: el horario de atención por
/// día de la semana y los días inhábiles (sin fechas pasadas, con el día actual de America/Lima). Fallan hasta que T124 y T125 los
/// implementen.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class HorarioYDiasTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniAdministrador = "60000001";
    private const string DniPersonal = "60000002";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 3: horario de atención ----------

    [Fact]
    public async Task Un_horario_nuevo_empieza_sin_tramos()
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Get, "/admin/horario", cookie);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(0, (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("tramos").GetArrayLength());
    }

    [Fact]
    public async Task El_administrador_reemplaza_el_horario_completo_y_queda_en_la_auditoria()
    {
        var cookie = await SesionDeAdministradorAsync();
        var primero = new { tramos = new[] { Tramo(1, "08:00", "13:00"), Tramo(2, "08:00", "13:00"), Tramo(3, "08:00", "13:00") } };
        var segundo = new { tramos = new[] { Tramo(5, "14:00", "17:00"), Tramo(5, "08:00", "13:00") } };

        Assert.Equal(HttpStatusCode.OK, (await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, primero)).StatusCode);
        var guardado = await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, segundo);
        var leido = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/horario", cookie));

        Assert.Equal(HttpStatusCode.OK, guardado.StatusCode);
        var tramos = leido.GetProperty("tramos").EnumerateArray().ToList();
        Assert.Equal(2, tramos.Count); // el horario anterior se reemplazó por completo
        Assert.Equal(["08:00", "14:00"], tramos.Select(t => t.GetProperty("horaApertura").GetString()));
        Assert.All(tramos, t => Assert.Equal(5, t.GetProperty("diaSemana").GetInt32()));
        Assert.Equal(2, await _escenario.EventosDeAuditoriaAsync("horario.actualizado"));
    }

    /// <summary>T172 (FR-030, FR-032, escenario 17): el horario con refrigerio se guarda con dos tramos por día y el calendario lo aplica.</summary>
    [Fact]
    public async Task El_horario_con_refrigerio_se_guarda_con_dos_tramos_por_dia_y_el_calendario_de_la_institucion_lo_aplica()
    {
        var cookie = await SesionDeAdministradorAsync();
        var tramos = Enumerable.Range(1, 5).SelectMany(dia => new[] { Tramo(dia, "08:00", "13:00"), Tramo(dia, "14:00", "17:00") }).ToArray();

        var guardado = await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos });
        var leido = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/horario", cookie));

        Assert.Equal(HttpStatusCode.OK, guardado.StatusCode);
        Assert.Equal(10, leido.GetProperty("tramos").GetArrayLength());
        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var calendario = await ambito.ServiceProvider
            .GetRequiredService<MesaPartes.Application.Puertos.ICalendarioInstitucional>()
            .ObtenerAsync(TestContext.Current.CancellationToken);
        DateTimeOffset UtcDeLima(string hora) => DateTimeOffset.Parse(hora + "-05:00", System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
        Assert.True(calendario.EstaAbierto(UtcDeLima("2026-12-07T12:59:00")));
        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-07T13:00:00")));
        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-07T13:30:00")));
        Assert.True(calendario.EstaAbierto(UtcDeLima("2026-12-07T14:00:00")));
        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-07T17:00:00")));
        Assert.False(calendario.EstaAbierto(UtcDeLima("2026-12-12T09:00:00"))); // sábado sin tramos
    }

    /// <summary>T173 (FR-004, FR-030, escenario 19): el horario es información pública, sin sesión, ordenado y en HH:mm.</summary>
    [Fact]
    public async Task La_informacion_publica_de_la_institucion_trae_el_horario_ordenado_y_sin_sesion()
    {
        var cookie = await SesionDeAdministradorAsync();
        var tramos = new[] { Tramo(2, "14:00", "17:00"), Tramo(1, "14:00", "17:00"), Tramo(1, "08:00", "13:00"), Tramo(2, "08:00", "13:00") };
        await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos });

        var publica = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", ApoyoDeAcceso.SubdominioA));

        var horario = publica.GetProperty("horario").EnumerateArray().ToList();
        Assert.Equal([(1, "08:00", "13:00"), (1, "14:00", "17:00"), (2, "08:00", "13:00"), (2, "14:00", "17:00")],
            horario.Select(t => (t.GetProperty("diaSemana").GetInt32(), t.GetProperty("horaApertura").GetString(), t.GetProperty("horaCierre").GetString())));
    }

    [Fact]
    public async Task La_informacion_publica_sin_horario_configurado_trae_el_horario_vacio()
    {
        var publica = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", ApoyoDeAcceso.SubdominioA));

        Assert.Equal(0, publica.GetProperty("horario").GetArrayLength());
    }

    [Fact]
    public async Task Cada_institucion_publica_solo_su_horario_y_un_cambio_se_refleja_de_inmediato()
    {
        var cookie = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos = new[] { Tramo(1, "08:00", "13:00") } });
        var antes = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", ApoyoDeAcceso.SubdominioA));
        await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos = new[] { Tramo(3, "09:00", "12:00"), Tramo(4, "09:00", "12:00") } });

        var despues = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", ApoyoDeAcceso.SubdominioA));
        var otra = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "invita-b"));

        Assert.Equal(1, antes.GetProperty("horario").GetArrayLength());
        Assert.Equal([3, 4], despues.GetProperty("horario").EnumerateArray().Select(t => t.GetProperty("diaSemana").GetInt32()));
        Assert.Equal(0, otra.GetProperty("horario").GetArrayLength());
    }

    [Theory]
    [InlineData("08:00", "13:00", "12:00", "15:00")] // se superponen
    [InlineData("14:00", "17:00", "16:00", "18:00")] // se superponen en la tarde
    [InlineData("09:00", "10:00", "08:00", "13:00")] // uno contiene al otro
    [InlineData("13:00", "08:00", "14:00", "15:00")] // cierre anterior a la apertura
    public async Task Los_tramos_superpuestos_o_con_cierre_anterior_se_rechazan_y_no_cambia_el_horario(
        string apertura1, string cierre1, string apertura2, string cierre2)
    {
        var cookie = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos = new[] { Tramo(1, "09:00", "10:00") } });

        var respuesta = await PedirAsync(HttpMethod.Put, "/admin/horario", cookie,
            new { tramos = new[] { Tramo(2, apertura1, cierre1), Tramo(2, apertura2, cierre2) } });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("horario_invalido", await respuesta.CodigoDelProblemaAsync());
        var actual = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/horario", cookie));
        Assert.Equal(1, actual.GetProperty("tramos").GetArrayLength());
    }

    [Fact]
    public async Task Cada_institucion_tiene_su_horario()
    {
        var cookieA = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Put, "/admin/horario", cookieA, new { tramos = new[] { Tramo(1, "08:00", "13:00") } });
        var administradorB = await _escenario.CrearCuentaAsync(
            "60000009", "adminb@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: _escenario.InstitucionB);
        var cookieB = await _escenario.SesionActivaAsync(administradorB);

        var deB = await _escenario.PedirAsync(HttpMethod.Get, "/admin/horario", ApoyoDeAcceso.SubdominioB, null, cookieB);

        Assert.Equal(0, (await EscenarioDeInvitaciones.JsonAsync(deB)).GetProperty("tramos").GetArrayLength());
    }

    // ---------- escenario 4: días inhábiles ----------

    [Fact]
    public async Task El_administrador_registra_un_dia_inhabil_futuro_y_lo_ve_en_la_lista_y_en_la_auditoria()
    {
        var cookie = await SesionDeAdministradorAsync();

        var creado = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo = "Navidad" });
        var lista = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/dias-inhabiles", cookie));

        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        var dia = await EscenarioDeInvitaciones.JsonAsync(creado);
        Assert.Equal("2026-12-25", dia.GetProperty("fecha").GetString());
        Assert.Equal("Navidad", dia.GetProperty("motivo").GetString());
        Assert.NotEqual(Guid.Empty, dia.GetProperty("id").GetGuid());
        Assert.Equal(["2026-12-25"], lista.EnumerateArray().Select(d => d.GetProperty("fecha").GetString()));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("dia_inhabil.creado"));
    }

    [Fact]
    public async Task Hoy_en_Lima_es_una_fecha_valida_y_ayer_se_rechaza_con_fecha_pasada()
    {
        var cookie = await SesionDeAdministradorAsync();

        var hoy = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-01", motivo = "Paro" });
        var ayer = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-11-30", motivo = "Ayer" });

        Assert.Equal(HttpStatusCode.Created, hoy.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, ayer.StatusCode);
        Assert.Equal("fecha_pasada", await ayer.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM dias_inhabiles"));
    }

    [Fact]
    public async Task Una_fecha_repetida_se_rechaza_con_dia_inhabil_duplicado()
    {
        var cookie = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo = "Navidad" });

        var repetido = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo = "Otra vez" });

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal("dia_inhabil_duplicado", await repetido.CodigoDelProblemaAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    public async Task El_motivo_es_obligatorio(string motivo)
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await respuesta.CodigoDelProblemaAsync());
    }

    [Fact]
    public async Task Un_dia_inhabil_futuro_se_edita_y_se_elimina()
    {
        var cookie = await SesionDeAdministradorAsync();
        var dia = (await EscenarioDeInvitaciones.JsonAsync(
            await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo = "Navidad" }))).GetProperty("id").GetGuid();

        var editado = await PedirAsync(HttpMethod.Put, $"/admin/dias-inhabiles/{dia}", cookie, new { fecha = "2026-12-26", motivo = "Día siguiente" });
        var eliminado = await PedirAsync(HttpMethod.Delete, $"/admin/dias-inhabiles/{dia}", cookie);

        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        Assert.Equal("2026-12-26", (await EscenarioDeInvitaciones.JsonAsync(editado)).GetProperty("fecha").GetString());
        Assert.Equal(HttpStatusCode.NoContent, eliminado.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM dias_inhabiles"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("dia_inhabil.editado"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("dia_inhabil.eliminado"));
    }

    [Fact]
    public async Task Cuando_la_fecha_ya_paso_no_se_puede_editar_ni_eliminar_ni_mover_a_una_fecha_pasada()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookie = await _escenario.SesionActivaAsync(administrador);
        var dia = (await EscenarioDeInvitaciones.JsonAsync(
            await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-02", motivo = "Paro" }))).GetProperty("id").GetGuid();
        var otro = (await EscenarioDeInvitaciones.JsonAsync(
            await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-20", motivo = "Feriado" }))).GetProperty("id").GetGuid();

        var haciaElPasado = await PedirAsync(HttpMethod.Put, $"/admin/dias-inhabiles/{otro}", cookie, new { fecha = "2026-11-20", motivo = "Pasado" });
        _escenario.Reloj.Avanzar(TimeSpan.FromDays(3)); // el 2 de diciembre ya pasó en Lima (y la sesión anterior venció)
        cookie = await _escenario.SesionActivaAsync(administrador);
        var editar = await PedirAsync(HttpMethod.Put, $"/admin/dias-inhabiles/{dia}", cookie, new { fecha = "2026-12-10", motivo = "Cambio" });
        var eliminar = await PedirAsync(HttpMethod.Delete, $"/admin/dias-inhabiles/{dia}", cookie);

        Assert.Equal("fecha_pasada", await haciaElPasado.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, editar.StatusCode);
        Assert.Equal("fecha_pasada", await editar.CodigoDelProblemaAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, eliminar.StatusCode);
        Assert.Equal("fecha_pasada", await eliminar.CodigoDelProblemaAsync());
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM dias_inhabiles"));
    }

    [Fact]
    public async Task La_lista_admite_filtrar_desde_una_fecha_y_sale_ordenada()
    {
        var cookie = await SesionDeAdministradorAsync();
        foreach (var (fecha, motivo) in new[] { ("2026-12-25", "Navidad"), ("2026-12-08", "Feriado"), ("2027-01-01", "Año nuevo") })
        {
            await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha, motivo });
        }

        var todos = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/dias-inhabiles", cookie));
        var desde = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/dias-inhabiles?desde=2026-12-20", cookie));

        Assert.Equal(["2026-12-08", "2026-12-25", "2027-01-01"], todos.EnumerateArray().Select(d => d.GetProperty("fecha").GetString()));
        Assert.Equal(["2026-12-25", "2027-01-01"], desde.EnumerateArray().Select(d => d.GetProperty("fecha").GetString()));
    }

    // ---------- permisos ----------

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.Director)]
    [InlineData(Roles.ResponsableDeArea)]
    public async Task Solo_el_administrador_de_la_institucion_configura_horario_y_dias(string rol)
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniPersonal, "personal@ejemplo.pe", conSegundoFactor: true, rolDePersonal: rol);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var horario = await PedirAsync(HttpMethod.Put, "/admin/horario", cookie, new { tramos = new[] { Tramo(1, "08:00", "13:00") } });
        var dia = await PedirAsync(HttpMethod.Post, "/admin/dias-inhabiles", cookie, new { fecha = "2026-12-25", motivo = "Navidad" });

        Assert.Equal(HttpStatusCode.Forbidden, horario.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, dia.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM horarios_tramos"));
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/admin/horario", ApoyoDeAcceso.SubdominioA);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    // ---------- apoyo ----------

    private static object Tramo(int dia, string apertura, string cierre) => new { diaSemana = dia, horaApertura = apertura, horaCierre = cierre };

    private async Task<string> SesionDeAdministradorAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return await _escenario.SesionActivaAsync(administrador);
    }

    private Task<HttpResponseMessage> PedirAsync(HttpMethod metodo, string ruta, string cookie, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeAcceso.SubdominioA, cuerpo, cookie);
}
