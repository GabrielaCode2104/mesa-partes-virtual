using System.Globalization;
using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Administracion;

/// <summary>
/// T120 (FR-036), escenario 7 de la historia 5: el administrador de la institución consulta la auditoría de su institución, con
/// filtros por acción y fechas, orden del más reciente al más antiguo y paginación. No muestra eventos de otras instituciones ni
/// datos personales. Falla hasta que T124 y T125 lo implementen.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AuditoriaListaTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const int TamanoDePagina = 20;

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task El_administrador_ve_los_eventos_de_su_institucion_del_mas_reciente_al_mas_antiguo()
    {
        var cookie = await SesionDeAdministradorAsync();
        // Los eventos van en el futuro del reloj simulado para quedar por encima de los del inicio de sesión del propio administrador.
        await InsertarEventoAsync(_escenario.InstitucionA, "area.creada", _escenario.Reloj.AhoraUtc.AddHours(1));
        await InsertarEventoAsync(_escenario.InstitucionA, "personal.alta", _escenario.Reloj.AhoraUtc.AddHours(3), resultado: "fallo", motivo: "sin permiso");
        await InsertarEventoAsync(_escenario.InstitucionB, "area.creada", _escenario.Reloj.AhoraUtc.AddHours(2));

        var pagina = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria", cookie));

        Assert.Equal(1, pagina.GetProperty("pagina").GetInt32());
        Assert.Equal(1, pagina.GetProperty("totalPaginas").GetInt32());
        var eventos = pagina.GetProperty("eventos").EnumerateArray().ToList();
        var acciones = eventos.Select(e => e.GetProperty("accion").GetString()).ToList();
        Assert.Equal("personal.alta", acciones[0]); // el más reciente primero; el de la otra institución no aparece
        Assert.Equal(1, acciones.Count(a => a == "area.creada"));
        Assert.Equal("rechazado", eventos[0].GetProperty("resultado").GetString());
        Assert.Equal("sin permiso", eventos[0].GetProperty("motivo").GetString());
        Assert.Equal("correcto", eventos.Single(e => e.GetProperty("accion").GetString() == "area.creada").GetProperty("resultado").GetString());
    }

    [Fact]
    public async Task Los_eventos_no_llevan_datos_personales_ni_de_origen()
    {
        var cookie = await SesionDeAdministradorAsync();
        await InsertarEventoAsync(_escenario.InstitucionA, "sesion.iniciada", _escenario.Reloj.AhoraUtc.AddMinutes(-5));

        var cuerpo = await (await PedirAsync("/admin/auditoria", cookie)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("admin@ejemplo.pe", cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain(DniAdministrador, cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain("huella", cuerpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("direccionIp", cuerpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Se_filtra_por_accion_y_por_fechas()
    {
        var cookie = await SesionDeAdministradorAsync();
        var ahora = _escenario.Reloj.AhoraUtc;
        await InsertarEventoAsync(_escenario.InstitucionA, "area.creada", ahora.AddDays(-10));
        await InsertarEventoAsync(_escenario.InstitucionA, "area.creada", ahora.AddDays(-2));
        await InsertarEventoAsync(_escenario.InstitucionA, "personal.baja", ahora.AddDays(-2));

        var porAccion = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=personal.baja", cookie));
        var porFechas = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(
            $"/admin/auditoria?accion=area.creada&desde={Uri.EscapeDataString(ahora.AddDays(-5).ToString("O", CultureInfo.InvariantCulture))}" +
            $"&hasta={Uri.EscapeDataString(ahora.ToString("O", CultureInfo.InvariantCulture))}", cookie));

        Assert.Equal(["personal.baja"], porAccion.GetProperty("eventos").EnumerateArray().Select(e => e.GetProperty("accion").GetString()));
        Assert.Equal(1, porFechas.GetProperty("eventos").GetArrayLength());
    }

    [Fact]
    public async Task Pagina_de_20_en_20_con_el_total_de_paginas()
    {
        var cookie = await SesionDeAdministradorAsync();
        for (var i = 0; i < 25; i++)
        {
            await InsertarEventoAsync(_escenario.InstitucionA, "area.editada", _escenario.Reloj.AhoraUtc.AddMinutes(-i - 1));
        }

        var primera = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=area.editada", cookie));
        var segunda = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=area.editada&pagina=2", cookie));

        Assert.Equal(TamanoDePagina, primera.GetProperty("eventos").GetArrayLength());
        Assert.Equal(2, primera.GetProperty("totalPaginas").GetInt32());
        Assert.Equal(5, segunda.GetProperty("eventos").GetArrayLength());
        Assert.Equal(2, segunda.GetProperty("pagina").GetInt32());
    }

    [Fact]
    public async Task Una_pagina_inexistente_o_invalida_no_rompe_la_consulta()
    {
        var cookie = await SesionDeAdministradorAsync();

        var pasada = await PedirAsync("/admin/auditoria?pagina=99", cookie);
        var invalida = await PedirAsync("/admin/auditoria?pagina=0", cookie);

        Assert.Equal(HttpStatusCode.OK, pasada.StatusCode);
        Assert.Equal(0, (await EscenarioDeInvitaciones.JsonAsync(pasada)).GetProperty("eventos").GetArrayLength());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.StatusCode);
        Assert.Equal("validacion", await invalida.CodigoDelProblemaAsync());
    }

    [Theory]
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.Director)]
    public async Task Solo_el_administrador_de_la_institucion_consulta_la_auditoria(string rol)
    {
        var cuenta = await _escenario.CrearCuentaAsync("60000002", "personal@ejemplo.pe", conSegundoFactor: true, rolDePersonal: rol);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        Assert.Equal(HttpStatusCode.Forbidden, (await PedirAsync("/admin/auditoria", cookie)).StatusCode);
    }

    [Fact]
    public async Task Sin_sesion_responde_401()
    {
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await _escenario.PedirAsync(HttpMethod.Get, "/admin/auditoria", ApoyoDeAcceso.SubdominioA)).StatusCode);
    }

    private const string DniAdministrador = "60000001";

    private async Task<string> SesionDeAdministradorAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return await _escenario.SesionActivaAsync(administrador);
    }

    private Task<HttpResponseMessage> PedirAsync(string ruta, string cookie)
        => _escenario.PedirAsync(HttpMethod.Get, ruta, ApoyoDeAcceso.SubdominioA, null, cookie);

    // ---------- T177 (P081): nombre de la entidad, sin identificadores ni datos personales ----------

    private async Task<(string Cookie, Guid Id)> AdministradorConIdAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return (await _escenario.SesionActivaAsync(administrador), administrador.Id);
    }

    private static JsonElement EventoDe(JsonElement pagina, string accion)
        => pagina.GetProperty("eventos").EnumerateArray().Single(e => e.GetProperty("accion").GetString() == accion);

    [Fact]
    public async Task Un_evento_sobre_una_persona_del_personal_trae_su_nombre()
    {
        var (cookie, _) = await AdministradorConIdAsync();
        var personal = await _escenario.CrearCuentaAsync("60000002", "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        await InsertarEventoAsync(_escenario.InstitucionA, "personal.baja", _escenario.Reloj.AhoraUtc.AddHours(1), entidadTipo: "usuario", entidadId: personal.Id);

        var evento = EventoDe(await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=personal.baja", cookie)), "personal.baja");

        Assert.Equal("Rosa Quispe", evento.GetProperty("entidadNombre").GetString());
        Assert.False(evento.GetProperty("entidadEsUsted").GetBoolean());
        Assert.Equal(personal.Id, evento.GetProperty("entidadId").GetGuid());
    }

    [Fact]
    public async Task Un_evento_sobre_la_cuenta_que_consulta_se_marca_como_usted()
    {
        var (cookie, id) = await AdministradorConIdAsync();
        await InsertarEventoAsync(_escenario.InstitucionA, "personal.modificado", _escenario.Reloj.AhoraUtc.AddHours(1), entidadTipo: "usuario", entidadId: id);

        var evento = EventoDe(await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=personal.modificado", cookie)), "personal.modificado");

        Assert.True(evento.GetProperty("entidadEsUsted").GetBoolean());
    }

    [Fact]
    public async Task Un_evento_sobre_un_area_trae_el_nombre_del_area()
    {
        var (cookie, _) = await AdministradorConIdAsync();
        var area = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(
            HttpMethod.Post, "/admin/areas", ApoyoDeAcceso.SubdominioA, new { nombre = "Secretaría Académica" }, cookie));
        await InsertarEventoAsync(_escenario.InstitucionA, "area.editada", _escenario.Reloj.AhoraUtc.AddHours(1), entidadTipo: "area", entidadId: area.GetProperty("id").GetGuid());

        var evento = EventoDe(await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria?accion=area.editada", cookie)), "area.editada");

        Assert.Equal("Secretaría Académica", evento.GetProperty("entidadNombre").GetString());
        Assert.False(evento.GetProperty("entidadEsUsted").GetBoolean());
    }

    [Fact]
    public async Task Un_evento_sobre_alguien_que_no_es_del_personal_o_de_otra_institucion_no_trae_nombre()
    {
        var (cookie, _) = await AdministradorConIdAsync();
        var administrado = await _escenario.CrearCuentaAsync("45678123", "persona@ejemplo.pe");
        var deOtraInstitucion = await _escenario.CrearCuentaAsync(
            "60000003", "otra@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes, institucion: _escenario.InstitucionB);
        await InsertarEventoAsync(_escenario.InstitucionA, "administrado.busqueda_para_restablecimiento", _escenario.Reloj.AhoraUtc.AddHours(1), entidadTipo: "usuario", entidadId: administrado.Id);
        await InsertarEventoAsync(_escenario.InstitucionA, "personal.alta", _escenario.Reloj.AhoraUtc.AddHours(2), entidadTipo: "usuario", entidadId: deOtraInstitucion.Id);
        await InsertarEventoAsync(_escenario.InstitucionA, "area.creada", _escenario.Reloj.AhoraUtc.AddHours(3), entidadTipo: "area", entidadId: Guid.NewGuid());

        var pagina = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync("/admin/auditoria", cookie));

        foreach (var accion in new[] { "administrado.busqueda_para_restablecimiento", "personal.alta", "area.creada" })
        {
            var evento = EventoDe(pagina, accion);
            Assert.True(!evento.TryGetProperty("entidadNombre", out var nombre) || nombre.ValueKind == JsonValueKind.Null, accion);
            Assert.False(evento.GetProperty("entidadEsUsted").GetBoolean(), accion);
        }
    }

    private async Task InsertarEventoAsync(
        Guid institucion, string accion, DateTimeOffset ocurrioEn, string resultado = "exito", string? motivo = null,
        string? entidadTipo = null, Guid? entidadId = null)
    {
        await using var conexion = await _escenario.AbrirComoAplicacionAsync("institucion", institucion);
        await using var comando = new NpgsqlCommand(
            "INSERT INTO auditoria (id, institucion_id, ocurrio_en, accion, resultado, motivo, entidad_tipo, entidad_id) VALUES (gen_random_uuid(), @i, @o, @a, @r, @m, @et, @ei)",
            conexion);
        comando.Parameters.AddWithValue("i", institucion);
        comando.Parameters.AddWithValue("o", ocurrioEn);
        comando.Parameters.AddWithValue("a", accion);
        comando.Parameters.AddWithValue("r", resultado);
        comando.Parameters.AddWithValue("m", (object?)motivo ?? DBNull.Value);
        comando.Parameters.AddWithValue("et", (object?)entidadTipo ?? DBNull.Value);
        comando.Parameters.AddWithValue("ei", (object?)entidadId ?? DBNull.Value);
        await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
