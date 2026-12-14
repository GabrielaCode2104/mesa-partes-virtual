using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Domain.Seguridad;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T075 (FR-001 a FR-003, FR-006; escenarios 1, 3, 7 y la edición) con la API real y PostgreSQL real: registro y edición de una
/// institución por el superadministrador, subdominio repetido y reservado, comprobación de disponibilidad, color con contraste
/// insuficiente, logotipo validado por firma de bytes, listado, búsqueda y autorización. Fallan hasta que T082 cree los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class RegistroDeInstitucionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private Task<HttpResponseMessage> Plataforma(HttpMethod metodo, string ruta, object? cuerpo = null, string? cookie = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeInstituciones.Plataforma, cuerpo, cookie ?? _super);

    private async Task<(Guid Id, JsonElement Cuerpo)> RegistrarAsync(object? solicitud = null)
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", solicitud ?? ApoyoDeInstituciones.NuevaInstitucion());
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        return (cuerpo.GetProperty("id").GetGuid(), cuerpo);
    }

    private static string Codigo(JsonElement problema) => problema.GetProperty("codigo").GetString()!;

    // ---------- escenario 1: registro ----------

    [Fact]
    public async Task Registrar_una_institucion_la_deja_activa_y_accesible_en_su_subdominio()
    {
        var (id, cuerpo) = await RegistrarAsync();

        Assert.True(Domain.Compartido.Identificadores.EsUuidV7(id));
        Assert.Equal("Colegio Nuevo", cuerpo.GetProperty("nombre").GetString());
        Assert.Equal("privada", cuerpo.GetProperty("tipo").GetString());
        Assert.Equal("colegio-nuevo", cuerpo.GetProperty("subdominio").GetString());
        Assert.Equal("activa", cuerpo.GetProperty("estado").GetString());
        Assert.Equal("#1F3A5F", cuerpo.GetProperty("colorInstitucional").GetString());

        var identidad = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "colegio-nuevo");
        Assert.Equal(HttpStatusCode.OK, identidad.StatusCode);
        Assert.Equal("Colegio Nuevo", (await EscenarioDeInvitaciones.JsonAsync(identidad)).GetProperty("nombre").GetString());
    }

    // T507 (FR-319 d): el nombre con tildes y Ñ llega igual a la casilla, tanto al registrarlo como al leer la identidad pública.
    [Fact]
    public async Task El_nombre_de_la_institucion_conserva_las_tildes_y_la_enie_de_ida_y_vuelta()
    {
        const string nombre = "I.E. Ñandú Señora de la Asunción – Año Único";

        var (id, registrada) = await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(subdominio: "nandu", nombre: nombre));

        Assert.Equal(nombre, registrada.GetProperty("nombre").GetString());
        var identidad = await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "nandu");
        Assert.Equal(HttpStatusCode.OK, identidad.StatusCode);
        // Los bytes de la respuesta son UTF-8 y declaran su charset, así que ningún cliente puede leerlos mal.
        Assert.Equal("utf-8", identidad.Content.Headers.ContentType?.CharSet);
        var bytes = await identidad.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(nombre, JsonDocument.Parse(bytes).RootElement.GetProperty("nombre").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM instituciones WHERE id = '{id}' AND nombre = '{nombre}'"));
    }

    [Fact]
    public async Task El_registro_queda_en_la_auditoria_de_plataforma_sin_datos_personales()
    {
        var (id, _) = await RegistrarAsync();

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'institucion.registrada' AND entidad_id = '{id}' " +
            "AND institucion_id IS NULL AND entidad_tipo = 'institucion'"));
        Assert.Equal(0, await _escenario.ContarAsync(
            "SELECT count(*) FROM auditoria WHERE coalesce(motivo, '') ILIKE '%rosa%' OR coalesce(motivo, '') ILIKE '%ejemplo.pe%'"));
    }

    [Fact]
    public async Task El_registro_normaliza_el_subdominio_y_el_color()
    {
        var (_, cuerpo) = await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(subdominio: "Colegio-Mayus", color: "#1f3a5f"));

        Assert.Equal("colegio-mayus", cuerpo.GetProperty("subdominio").GetString());
        Assert.Equal("#1F3A5F", cuerpo.GetProperty("colorInstitucional").GetString());
    }

    // ---------- escenario 3: subdominio repetido ----------

    [Theory]
    [InlineData("invita-a")]
    [InlineData("INVITA-A")]
    public async Task Un_subdominio_repetido_se_rechaza_con_409_subdominio_en_uso(string subdominio)
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(subdominio: subdominio));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("subdominio_en_uso", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
    }

    // ---------- escenario 7: subdominio reservado ----------

    [Theory]
    [InlineData("www")]
    [InlineData("api")]
    [InlineData("admin")]
    [InlineData("app")]
    [InlineData("mail")]
    [InlineData("static")]
    [InlineData("status")]
    [InlineData("correo")]
    public async Task Un_subdominio_reservado_se_rechaza_con_422_subdominio_reservado(string reservado)
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(subdominio: reservado));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("subdominio_reservado", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("-colegio")]
    [InlineData("colegio-")]
    [InlineData("co_legio")]
    [InlineData("colegio.nuevo")]
    public async Task Un_subdominio_con_formato_invalido_se_rechaza_con_422_validacion(string subdominio)
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(subdominio: subdominio));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
    }

    // ---------- FR-006: color ----------

    [Fact]
    public async Task Un_color_con_contraste_insuficiente_se_rechaza_y_no_se_crea_nada()
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(color: "#F3EBDD"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("contraste_insuficiente", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE rol = 'administrador_institucion'"));
    }

    [Theory]
    [InlineData("nombre", "ab")]
    [InlineData("tipo", "mixta")]
    [InlineData("colorInstitucional", "azul")]
    public async Task Los_datos_invalidos_se_rechazan_con_422_validacion(string campo, string valor)
    {
        var solicitud = new Dictionary<string, object>
        {
            ["nombre"] = "Colegio Nuevo",
            ["tipo"] = "privada",
            ["subdominio"] = "colegio-nuevo",
            ["colorInstitucional"] = "#1F3A5F",
            ["primerAdministrador"] = new { nombres = "Rosa Quispe", correo = "rosa.quispe@ejemplo.pe" },
        };
        solicitud[campo] = valor;

        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", solicitud);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
    }

    // ---------- disponibilidad ----------

    [Theory]
    [InlineData("colegio-libre", true, null)]
    [InlineData("invita-a", false, "en_uso")]
    [InlineData("www", false, "reservado")]
    [InlineData("ab", false, "formato_invalido")]
    [InlineData("Colegio_Mal", false, "formato_invalido")]
    public async Task La_disponibilidad_indica_si_el_subdominio_se_puede_usar_y_por_que_no(string valor, bool disponible, string? motivo)
    {
        var respuesta = await Plataforma(HttpMethod.Get, $"/plataforma/subdominios/disponibilidad?valor={Uri.EscapeDataString(valor)}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(disponible, cuerpo.GetProperty("disponible").GetBoolean());
        Assert.Equal(motivo, cuerpo.TryGetProperty("motivo", out var m) ? m.GetString() : null);
    }

    // ---------- edición ----------

    [Fact]
    public async Task Editar_cambia_nombre_tipo_y_color_y_la_identidad_publica_lo_refleja_de_inmediato()
    {
        var (id, _) = await RegistrarAsync();
        // Se consulta antes para dejar la identidad en la caché: la edición debe invalidarla.
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "colegio-nuevo")).StatusCode);

        var respuesta = await Plataforma(
            HttpMethod.Put, $"/plataforma/instituciones/{id}", new { nombre = "Colegio Renovado", tipo = "publica", colorInstitucional = "#5B2A86" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var editada = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("Colegio Renovado", editada.GetProperty("nombre").GetString());
        Assert.Equal("publica", editada.GetProperty("tipo").GetString());
        Assert.Equal("colegio-nuevo", editada.GetProperty("subdominio").GetString());

        var identidad = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "colegio-nuevo"));
        Assert.Equal("Colegio Renovado", identidad.GetProperty("nombre").GetString());
        Assert.Equal("#5B2A86", identidad.GetProperty("colorInstitucional").GetString());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = 'institucion.editada' AND entidad_id = '{id}'"));
    }

    [Fact]
    public async Task El_subdominio_no_se_edita_en_esta_entrega()
    {
        var (id, _) = await RegistrarAsync();

        var respuesta = await Plataforma(HttpMethod.Put, $"/plataforma/instituciones/{id}", new { nombre = "Colegio Renovado", subdominio = "otro-nombre" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("colegio-nuevo", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("subdominio").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "otro-nombre")).StatusCode);
    }

    [Fact]
    public async Task Editar_con_un_color_de_poco_contraste_o_un_nombre_corto_responde_422_y_no_cambia_nada()
    {
        var (id, _) = await RegistrarAsync();

        var color = await Plataforma(HttpMethod.Put, $"/plataforma/instituciones/{id}", new { colorInstitucional = "#FFFF00" });
        var nombre = await Plataforma(HttpMethod.Put, $"/plataforma/instituciones/{id}", new { nombre = "ab" });

        Assert.Equal("contraste_insuficiente", Codigo(await EscenarioDeInvitaciones.JsonAsync(color)));
        Assert.Equal("validacion", Codigo(await EscenarioDeInvitaciones.JsonAsync(nombre)));
        var detalle = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Get, $"/plataforma/instituciones/{id}"));
        Assert.Equal("Colegio Nuevo", detalle.GetProperty("nombre").GetString());
        Assert.Equal("#1F3A5F", detalle.GetProperty("colorInstitucional").GetString());
    }

    [Fact]
    public async Task Editar_o_consultar_una_institucion_inexistente_responde_404()
    {
        var inexistente = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await Plataforma(HttpMethod.Get, $"/plataforma/instituciones/{inexistente}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Plataforma(HttpMethod.Put, $"/plataforma/instituciones/{inexistente}", new { nombre = "Otro nombre" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{inexistente}/desactivar")).StatusCode);
    }

    // ---------- logotipo ----------

    [Fact]
    public async Task Subir_un_PNG_valido_guarda_el_logotipo_con_una_URL_basada_en_su_contenido()
    {
        var (id, _) = await RegistrarAsync();

        var respuesta = await _escenario.SubirLogotipoAsync(id, ApoyoDeInstituciones.Png(200, 200), _super);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var url = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("logotipoUrl").GetString()!;
        Assert.StartsWith($"https://static.{EscenarioDeInvitaciones.Dominio}/instituciones/{id}/logotipo/", url, StringComparison.Ordinal);
        Assert.EndsWith(".png", url, StringComparison.Ordinal);

        var identidad = await EscenarioDeInvitaciones.JsonAsync(await _escenario.PedirAsync(HttpMethod.Get, "/institucion/actual", "colegio-nuevo"));
        Assert.Equal(url, identidad.GetProperty("logotipoUrl").GetString());
    }

    [Fact]
    public async Task Reemplazar_el_logotipo_cambia_la_URL_y_el_mismo_contenido_da_la_misma_URL()
    {
        var (id, _) = await RegistrarAsync();
        var primero = await UrlDelLogotipoAsync(id, ApoyoDeInstituciones.Png(200, 200));
        var repetido = await UrlDelLogotipoAsync(id, ApoyoDeInstituciones.Png(200, 200));
        var otro = await UrlDelLogotipoAsync(id, ApoyoDeInstituciones.Png(180, 180));

        Assert.Equal(primero, repetido);
        Assert.NotEqual(primero, otro);
    }

    [Fact]
    public async Task El_formato_se_decide_por_la_firma_y_no_por_el_nombre_ni_el_tipo_de_contenido_declarados()
    {
        var (id, _) = await RegistrarAsync();

        // Un PNG verdadero declarado como SVG se acepta como PNG: el nombre y el Content-Type no cuentan.
        var png = await _escenario.SubirLogotipoAsync(id, ApoyoDeInstituciones.Png(100, 100), _super, "logo.svg", "image/svg+xml");
        Assert.Equal(HttpStatusCode.OK, png.StatusCode);
        Assert.EndsWith(".png", (await EscenarioDeInvitaciones.JsonAsync(png)).GetProperty("logotipoUrl").GetString(), StringComparison.Ordinal);

        // Un SVG declarado como PNG se rechaza.
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        var rechazado = await _escenario.SubirLogotipoAsync(id, svg, _super, "logo.png", "image/png");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazado.StatusCode);
        Assert.Equal("logotipo_formato_invalido", Codigo(await EscenarioDeInvitaciones.JsonAsync(rechazado)));
    }

    [Fact]
    public async Task Un_logotipo_de_mas_de_1_MB_responde_413_logotipo_demasiado_grande()
    {
        var (id, _) = await RegistrarAsync();

        var respuesta = await _escenario.SubirLogotipoAsync(id, ApoyoDeInstituciones.Png(100, 100, relleno: 1_048_576), _super);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, respuesta.StatusCode);
        Assert.Equal("logotipo_demasiado_grande", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
    }

    [Fact]
    public async Task Un_logotipo_rechazado_no_cambia_el_anterior()
    {
        var (id, _) = await RegistrarAsync();
        var anterior = await UrlDelLogotipoAsync(id, ApoyoDeInstituciones.Png(100, 100));

        var rechazado = await _escenario.SubirLogotipoAsync(id, ApoyoDeInstituciones.Png(2000, 2000), _super);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazado.StatusCode);
        var detalle = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Get, $"/plataforma/instituciones/{id}"));
        Assert.Equal(anterior, detalle.GetProperty("logotipoUrl").GetString());
    }

    private async Task<string> UrlDelLogotipoAsync(Guid id, byte[] contenido)
    {
        var respuesta = await _escenario.SubirLogotipoAsync(id, contenido, _super);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("logotipoUrl").GetString()!;
    }

    // ---------- listado y búsqueda ----------

    [Fact]
    public async Task El_listado_trae_las_instituciones_ordenadas_por_nombre_y_los_superadministradores_activos()
    {
        await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(subdominio: "zeta-cole", nombre: "Zeta Colegio"));
        await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(subdominio: "alfa-cole", nombre: "Alfa Colegio", correoAdministrador: "otra@ejemplo.pe"));

        var respuesta = await Plataforma(HttpMethod.Get, "/plataforma/instituciones");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        var nombres = cuerpo.GetProperty("instituciones").EnumerateArray().Select(i => i.GetProperty("nombre").GetString()).ToList();
        Assert.Equal(["Alfa Colegio", "Colegio del Sol", "Colegio Los Andes", "Zeta Colegio"], nombres);
        Assert.Equal(1, cuerpo.GetProperty("superadministradoresActivos").GetInt32());
    }

    [Theory]
    [InlineData("alfa", new[] { "Alfa Colegio" })]
    [InlineData("INVITA-B", new[] { "Colegio del Sol" })]
    [InlineData("colegio", new[] { "Alfa Colegio", "Colegio del Sol", "Colegio Los Andes" })]
    [InlineData("noexiste", new string[0])]
    public async Task La_busqueda_filtra_por_nombre_o_subdominio_sin_distinguir_mayusculas(string termino, string[] esperados)
    {
        await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(subdominio: "alfa-cole", nombre: "Alfa Colegio"));

        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones/buscar", new { termino });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var nombres = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("instituciones")
            .EnumerateArray().Select(i => i.GetProperty("nombre").GetString()).ToList();
        Assert.Equal(esperados, nombres);
    }

    [Fact]
    public async Task Los_comodines_del_termino_se_toman_como_texto()
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones/buscar", new { termino = "%%" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Empty((await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("instituciones").EnumerateArray());
    }

    [Fact]
    public async Task La_busqueda_exige_un_termino_de_2_a_100_caracteres_y_no_acepta_propiedades_ajenas()
    {
        foreach (var cuerpo in new object[]
                 {
                     new { termino = "a" }, new { termino = new string('a', 101) }, new { }, new { termino = "colegio", pagina = 0 },
                     new { termino = "colegio", otra = 1 },
                 })
        {
            var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones/buscar", cuerpo);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
            Assert.Equal("validacion", Codigo(await EscenarioDeInvitaciones.JsonAsync(respuesta)));
        }
    }

    [Fact]
    public async Task La_busqueda_no_acepta_el_termino_en_la_ruta_ni_en_la_consulta()
    {
        var enLaConsulta = await Plataforma(HttpMethod.Get, "/plataforma/instituciones?termino=colegio");
        var enLaRuta = await Plataforma(HttpMethod.Get, "/plataforma/instituciones/buscar/colegio");

        // La lista ignora los parámetros de consulta: nunca filtra por ellos.
        Assert.Equal(HttpStatusCode.OK, enLaConsulta.StatusCode);
        Assert.Equal(2, (await EscenarioDeInvitaciones.JsonAsync(enLaConsulta)).GetProperty("instituciones").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, enLaRuta.StatusCode);
    }

    // ---------- autorización ----------

    [Fact]
    public async Task Sin_sesion_las_rutas_de_plataforma_responden_401()
    {
        foreach (var (metodo, ruta) in new[]
                 {
                     (HttpMethod.Get, "/plataforma/instituciones"), (HttpMethod.Post, "/plataforma/instituciones"),
                     (HttpMethod.Post, "/plataforma/instituciones/buscar"), (HttpMethod.Get, "/plataforma/subdominios/disponibilidad?valor=abc"),
                     (HttpMethod.Get, $"/plataforma/instituciones/{Guid.CreateVersion7()}"),
                 })
        {
            var respuesta = await _escenario.PedirAsync(metodo, ruta, ApoyoDeInstituciones.Plataforma, metodo == HttpMethod.Get ? null : new { });

            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        }
    }

    [Fact]
    public async Task El_personal_de_una_institucion_no_puede_usar_las_rutas_de_plataforma()
    {
        var cookie = await _escenario.IniciarSesionDeInstitucionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion);

        // En su propio subdominio la sesión es válida pero el rol no alcanza (403); en el acceso de plataforma ni siquiera es válida (401).
        var enSuInstitucion = await _escenario.PedirAsync(HttpMethod.Get, "/plataforma/instituciones", "invita-a", cookie: cookie);
        var enLaPlataforma = await Plataforma(HttpMethod.Get, "/plataforma/instituciones", cookie: cookie);

        Assert.Equal(HttpStatusCode.Forbidden, enSuInstitucion.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, enLaPlataforma.StatusCode);
    }

    [Fact]
    public async Task La_sesion_de_un_superadministrador_no_vale_en_el_subdominio_de_una_institucion()
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Get, "/plataforma/instituciones", "invita-a", cookie: _super);

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Una_sesion_pendiente_de_segundo_factor_no_puede_registrar_instituciones()
    {
        var (usuario, _) = await _escenario.IniciarSesionDeSuperadministradorAsync();
        await using var ambito = _escenario.Ambito(null);
        var pendiente = await ambito.ServiceProvider.GetRequiredService<ISesiones>()
            .CrearAsync(usuario, null, Roles.Superadministrador, EstadosDeSesion.PendienteSegundoFactor, TestContext.Current.CancellationToken);

        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(), pendiente.Cookie);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
    }
}
