using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Administracion;

/// <summary>
/// T119 (FR-023, FR-027, FR-028, FR-029, FR-048), escenarios 1, 2, 5 y 6 de la historia 5 con la API real y PostgreSQL real: áreas,
/// alta, modificación y baja del personal (con revocación de sesiones), rechazo por falta de permisos y búsqueda de administrados
/// por DNI en el cuerpo. Fallan hasta que T123 y T125 los implementen.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class AreasYPersonalTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string DniAdministrador = "60000001";
    private const string DniPersonal = "60000002";

    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, EscenarioDeInvitaciones.SubirLimites);

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    // ---------- escenario 1: áreas ----------

    [Fact]
    public async Task El_administrador_crea_un_area_y_queda_en_la_auditoria()
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre = "Secretaría Académica", descripcion = "Trámites académicos" });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var area = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("Secretaría Académica", area.GetProperty("nombre").GetString());
        Assert.Equal("Trámites académicos", area.GetProperty("descripcion").GetString());
        Assert.True(area.GetProperty("activa").GetBoolean());
        Assert.NotEqual(Guid.Empty, area.GetProperty("id").GetGuid());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("area.creada"));
    }

    [Theory]
    [InlineData("Secretaría Académica")]
    [InlineData("secretaría académica")]
    [InlineData("  SECRETARÍA ACADÉMICA  ")]
    public async Task El_nombre_del_area_es_unico_sin_distinguir_mayusculas(string repetido)
    {
        var cookie = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre = "Secretaría Académica" });

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre = repetido });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("area_duplicada", await respuesta.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM areas"));
    }

    [Fact]
    public async Task Otra_institucion_puede_usar_el_mismo_nombre_de_area()
    {
        var cookieA = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Post, "/admin/areas", cookieA, new { nombre = "Tesorería" });
        var administradorB = await _escenario.CrearCuentaAsync(
            "60000009", "adminb@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: _escenario.InstitucionB);
        var cookieB = await _escenario.SesionActivaAsync(administradorB);

        var deB = await _escenario.PedirAsync(HttpMethod.Post, "/admin/areas", ApoyoDeAcceso.SubdominioB, new { nombre = "Tesorería" }, cookieB);

        Assert.Equal(HttpStatusCode.Created, deB.StatusCode);
    }

    [Theory]
    [InlineData("A")] // menos de 2 caracteres
    [InlineData("")]
    public async Task Un_nombre_de_area_invalido_se_rechaza(string nombre)
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await respuesta.CodigoDelProblemaAsync());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM areas"));
    }

    [Fact]
    public async Task La_lista_de_areas_sale_ordenada_por_nombre_con_las_desactivadas()
    {
        var cookie = await SesionDeAdministradorAsync();
        await CrearAreaAsync(cookie, "Tesorería");
        var biblioteca = await CrearAreaAsync(cookie, "Biblioteca");
        await CrearAreaAsync(cookie, "Archivo");
        await PedirAsync(HttpMethod.Post, $"/admin/areas/{biblioteca}/desactivar", cookie);

        var lista = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/areas", cookie));

        Assert.Equal(["Archivo", "Biblioteca", "Tesorería"], lista.EnumerateArray().Select(a => a.GetProperty("nombre").GetString()));
        Assert.Equal([true, false, true], lista.EnumerateArray().Select(a => a.GetProperty("activa").GetBoolean()));
    }

    [Fact]
    public async Task La_lista_de_areas_cuenta_las_personas_activas_que_atienden_cada_area()
    {
        // T403 (enmienda 19 del módulo 2, FR-293): solo perfiles activos de responsable de área o de director con esa área.
        var cookie = await SesionDeAdministradorAsync();
        var archivo = await CrearAreaAsync(cookie, "Archivo");
        var biblioteca = await CrearAreaAsync(cookie, "Biblioteca");
        async Task AsignarAsync(string dni, string correo, string rol, Guid area)
        {
            var cuenta = await _escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
            Assert.Equal(HttpStatusCode.OK, (await PedirAsync(HttpMethod.Put, $"/admin/personal/{cuenta.Id}", cookie, new { rol, areaId = area })).StatusCode);
            if (dni == "60000005")
            {
                Assert.Equal(HttpStatusCode.NoContent, (await PedirAsync(HttpMethod.Post, $"/admin/personal/{cuenta.Id}/baja", cookie)).StatusCode);
            }
        }

        await AsignarAsync("60000002", "responsable@ejemplo.pe", Roles.ResponsableDeArea, archivo);
        await AsignarAsync("60000003", "director@ejemplo.pe", Roles.Director, archivo);
        await AsignarAsync("60000004", "mesa@ejemplo.pe", Roles.MesaDePartes, biblioteca);
        await AsignarAsync("60000005", "de-baja@ejemplo.pe", Roles.ResponsableDeArea, biblioteca);

        var lista = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/areas", cookie));

        Assert.Equal([2, 0], lista.EnumerateArray().Select(a => a.GetProperty("personasQueAtienden").GetInt32()));
    }

    [Fact]
    public async Task El_administrador_edita_un_area_y_no_puede_repetir_el_nombre_de_otra()
    {
        var cookie = await SesionDeAdministradorAsync();
        var archivo = await CrearAreaAsync(cookie, "Archivo");
        await CrearAreaAsync(cookie, "Tesorería");

        var editada = await PedirAsync(HttpMethod.Put, $"/admin/areas/{archivo}", cookie, new { nombre = "Archivo Central", descripcion = "Custodia" });
        var repetida = await PedirAsync(HttpMethod.Put, $"/admin/areas/{archivo}", cookie, new { nombre = "tesorería" });

        Assert.Equal(HttpStatusCode.OK, editada.StatusCode);
        Assert.Equal("Archivo Central", (await EscenarioDeInvitaciones.JsonAsync(editada)).GetProperty("nombre").GetString());
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        Assert.Equal("area_duplicada", await repetida.CodigoDelProblemaAsync());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("area.editada"));
    }

    [Fact]
    public async Task Desactivar_un_area_la_conserva_y_queda_en_la_auditoria()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie, "Archivo");

        var respuesta = await PedirAsync(HttpMethod.Post, $"/admin/areas/{area}/desactivar", cookie);

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM areas WHERE activa = false"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("area.desactivada"));
    }

    [Fact]
    public async Task Un_area_inexistente_o_de_otra_institucion_responde_404_al_editar_y_desactivar()
    {
        var cookie = await SesionDeAdministradorAsync();
        var deB = Guid.CreateVersion7();
        await _escenario.EjecutarComoPropietarioAsync(
            $"INSERT INTO areas (id, institucion_id, nombre, activa) VALUES ('{deB}', '{_escenario.InstitucionB}', 'Área de B', true)");

        var editar = await PedirAsync(HttpMethod.Put, $"/admin/areas/{deB}", cookie, new { nombre = "Nombre nuevo" });
        var desactivar = await PedirAsync(HttpMethod.Post, $"/admin/areas/{Guid.CreateVersion7()}/desactivar", cookie);

        Assert.Equal(HttpStatusCode.NotFound, editar.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, desactivar.StatusCode);
    }

    // ---------- escenario 2: alta del personal ----------

    [Fact]
    public async Task El_administrador_invita_a_un_miembro_del_personal_y_la_persona_recibe_el_enlace()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie, "Secretaría Académica");

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/personal", cookie,
            new { nombres = "Lucía Paredes", correo = "lucia@ejemplo.pe", rol = Roles.ResponsableDeArea, areaId = area });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var personal = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal("Lucía Paredes", personal.GetProperty("nombres").GetString());
        Assert.Equal(Roles.ResponsableDeArea, personal.GetProperty("rol").GetString());
        Assert.Equal(area, personal.GetProperty("areaId").GetGuid());
        Assert.Equal("Secretaría Académica", personal.GetProperty("areaNombre").GetString());
        Assert.Equal("invitado", personal.GetProperty("estado").GetString());
        var correos = await _escenario.CorreosAAsync("lucia@ejemplo.pe");
        Assert.Contains(correos, texto => texto.Contains("/invitacion#token=", StringComparison.Ordinal));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("personal.alta"));
    }

    [Theory]
    [InlineData("responsable_area", false)] // el responsable de área exige un área
    [InlineData("administrado", false)] // no es un rol de personal
    [InlineData("superadministrador", false)]
    [InlineData("mesa_partes", true)] // el área no existe en la institución
    public async Task Los_datos_invalidos_del_alta_se_rechazan_sin_crear_la_invitacion(string rol, bool conAreaInexistente)
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/personal", cookie,
            new { nombres = "Lucía Paredes", correo = "lucia@ejemplo.pe", rol, areaId = conAreaInexistente ? Guid.CreateVersion7() : (Guid?)null });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await respuesta.CodigoDelProblemaAsync());
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE correo_idx IS NOT NULL AND creada_por <> '" + _escenario.CreadorDeInvitaciones + "'"));
    }

    [Fact]
    public async Task No_se_asigna_un_area_desactivada()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie, "Archivo");
        await PedirAsync(HttpMethod.Post, $"/admin/areas/{area}/desactivar", cookie);

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/personal", cookie,
            new { nombres = "Lucía Paredes", correo = "lucia@ejemplo.pe", rol = Roles.ResponsableDeArea, areaId = area });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
    }

    [Fact]
    public async Task La_lista_de_personal_llega_ordenada_por_nombre_con_invitados_activos_y_de_baja()
    {
        var cookie = await SesionDeAdministradorAsync();
        await PedirAsync(HttpMethod.Post, "/admin/personal", cookie, new { nombres = "Zoila Ramos", correo = "zoila@ejemplo.pe", rol = Roles.Director });
        await PedirAsync(HttpMethod.Post, "/admin/personal", cookie, new { nombres = "Ana Torres", correo = "ana@ejemplo.pe", rol = Roles.MesaDePartes });
        var activo = await _escenario.CrearCuentaAsync(DniPersonal, "mario@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        await PedirAsync(HttpMethod.Post, $"/admin/personal/{activo.Id}/baja", cookie);

        var lista = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/personal", cookie));

        var filas = lista.EnumerateArray().ToList();
        var nombres = filas.Select(f => f.GetProperty("nombres").GetString()).ToList();
        Assert.Equal(nombres.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase), nombres); // ordenada en memoria, tras descifrar
        Assert.Contains(filas, f => f.GetProperty("nombres").GetString() == "Ana Torres" && f.GetProperty("estado").GetString() == "invitado");
        Assert.Contains(filas, f => f.GetProperty("usuarioId").GetGuid() == activo.Id && f.GetProperty("estado").GetString() == "de_baja");
        Assert.Contains(filas, f => f.GetProperty("rol").GetString() == Roles.AdministradorDeInstitucion && f.GetProperty("estado").GetString() == "activo");
    }

    /// <summary>
    /// T164 (P079, FR-028, FR-029): el administrador que consulta la lista aparece en ella, marcado con <c>esUsted</c>, y las demás
    /// personas con <c>false</c>.
    /// </summary>
    [Fact]
    public async Task El_administrador_que_consulta_aparece_en_la_lista_marcado_como_usted()
    {
        var cookie = await SesionDeAdministradorAsync();
        var otra = await _escenario.CrearCuentaAsync(DniPersonal, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);

        var filas = (await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/personal", cookie))).EnumerateArray().ToList();

        var propia = filas.Single(f => f.GetProperty("rol").GetString() == Roles.AdministradorDeInstitucion);
        Assert.Equal("activo", propia.GetProperty("estado").GetString());
        Assert.True(propia.GetProperty("esUsted").GetBoolean());
        Assert.False(filas.Single(f => f.GetProperty("usuarioId").GetGuid() == otra.Id).GetProperty("esUsted").GetBoolean());
        Assert.Single(filas, f => f.GetProperty("esUsted").GetBoolean());
    }

    /// <summary>
    /// T164 (P079): un administrador activado antes de que existiera el perfil de personal (T123) no tiene perfil y no aparecía en la
    /// lista. El script de la migración le crea el perfil a partir de su invitación usada, con el mismo rol, sin duplicar los que ya
    /// existen y sin tocar a los de baja.
    /// </summary>
    [Fact]
    public async Task El_script_de_la_migracion_crea_el_perfil_que_falta_al_administrador_sin_duplicar_los_existentes()
    {
        var cookie = await SesionDeAdministradorAsync();
        var otra = await _escenario.CrearCuentaAsync(DniPersonal, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        await _escenario.EjecutarComoPropietarioAsync($"DELETE FROM perfiles_personal WHERE rol = '{Roles.AdministradorDeInstitucion}'");
        var antes = (await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/personal", cookie))).EnumerateArray().ToList();
        Assert.DoesNotContain(antes, f => f.GetProperty("rol").GetString() == Roles.AdministradorDeInstitucion);

        await _escenario.EjecutarComoPropietarioAsync(MesaPartes.Infrastructure.Persistencia.LectorDeScripts.Leer("completar_perfiles_de_personal.sql"));
        await _escenario.EjecutarComoPropietarioAsync(MesaPartes.Infrastructure.Persistencia.LectorDeScripts.Leer("completar_perfiles_de_personal.sql")); // idempotente

        var despues = (await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Get, "/admin/personal", cookie))).EnumerateArray().ToList();
        var administrador = despues.Single(f => f.GetProperty("rol").GetString() == Roles.AdministradorDeInstitucion);
        Assert.Equal("activo", administrador.GetProperty("estado").GetString());
        Assert.True(administrador.GetProperty("esUsted").GetBoolean());
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{otra.Id}'"));
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM perfiles_personal"));
    }

    /// <summary>T158 (P076, FR-023, escenario 13): la lista informa si cada persona tiene el segundo factor activo y nada más.</summary>
    [Fact]
    public async Task La_lista_de_personal_informa_si_cada_persona_tiene_el_segundo_factor_activo_sin_datos_sensibles()
    {
        var cookie = await SesionDeAdministradorAsync();
        var invitacion = await EscenarioDeInvitaciones.JsonAsync(await PedirAsync(HttpMethod.Post, "/admin/personal", cookie,
            new { nombres = "Ana Torres", correo = "ana@ejemplo.pe", rol = Roles.MesaDePartes }));
        var con = await _escenario.CrearCuentaAsync(DniPersonal, "con@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var sin = await _escenario.CrearCuentaAsync("60000003", "sin@ejemplo.pe", conSegundoFactor: false, rolDePersonal: Roles.Director);

        var respuesta = await PedirAsync(HttpMethod.Get, "/admin/personal", cookie);
        var cuerpo = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var filas = System.Text.Json.JsonDocument.Parse(cuerpo).RootElement.EnumerateArray().ToList();

        Assert.False(invitacion.GetProperty("segundoFactorActivo").GetBoolean()); // el alta informa false
        Assert.True(filas.Single(f => f.GetProperty("usuarioId").GetGuid() == con.Id).GetProperty("segundoFactorActivo").GetBoolean());
        Assert.False(filas.Single(f => f.GetProperty("usuarioId").GetGuid() == sin.Id).GetProperty("segundoFactorActivo").GetBoolean());
        Assert.False(filas.Single(f => f.GetProperty("nombres").GetString() == "Ana Torres").GetProperty("segundoFactorActivo").GetBoolean());
        string[] permitidas = ["usuarioId", "nombres", "rol", "areaId", "areaNombre", "estado", "segundoFactorActivo", "esUsted"];
        Assert.All(filas, f => Assert.All(f.EnumerateObject(), propiedad => Assert.Contains(propiedad.Name, permitidas)));
        Assert.DoesNotContain("clave", cuerpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("codigo", cuerpo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task El_administrador_modifica_el_rol_y_el_area_del_personal()
    {
        var cookie = await SesionDeAdministradorAsync();
        var area = await CrearAreaAsync(cookie, "Archivo");
        var personal = await _escenario.CrearCuentaAsync(DniPersonal, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);

        var respuesta = await PedirAsync(HttpMethod.Put, $"/admin/personal/{personal.Id}", cookie, new { rol = Roles.ResponsableDeArea, areaId = area });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(Roles.ResponsableDeArea, json.GetProperty("rol").GetString());
        Assert.Equal("Archivo", json.GetProperty("areaNombre").GetString());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("personal.modificado"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("personal.rol_cambiado"));
    }

    [Fact]
    public async Task Modificar_sin_area_a_un_responsable_o_a_alguien_inexistente_se_rechaza()
    {
        var cookie = await SesionDeAdministradorAsync();
        var personal = await _escenario.CrearCuentaAsync(DniPersonal, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);

        var sinArea = await PedirAsync(HttpMethod.Put, $"/admin/personal/{personal.Id}", cookie, new { rol = Roles.ResponsableDeArea });
        var inexistente = await PedirAsync(HttpMethod.Put, $"/admin/personal/{Guid.CreateVersion7()}", cookie, new { rol = Roles.Director });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinArea.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    // ---------- escenario 5: baja ----------

    [Fact]
    public async Task La_baja_revoca_las_sesiones_conserva_el_perfil_y_no_deja_iniciar_sesion()
    {
        var cookieAdministrador = await SesionDeAdministradorAsync();
        var personal = await _escenario.CrearCuentaAsync(DniPersonal, "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var cookiePersonal = await _escenario.SesionActivaAsync(personal);
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, cookiePersonal));

        var baja = await PedirAsync(HttpMethod.Post, $"/admin/personal/{personal.Id}/baja", cookieAdministrador);

        Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, cookiePersonal));
        var intento = await _escenario.IniciarSesionAsync(ApoyoDeAcceso.SubdominioA, personal.Dni);
        Assert.Equal(HttpStatusCode.Unauthorized, intento.StatusCode);
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM perfiles_personal WHERE usuario_id = '" + personal.Id + "' AND estado = 'de_baja'"));
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("personal.baja"));
    }

    [Fact]
    public async Task Dar_de_baja_a_alguien_inexistente_o_de_otra_institucion_responde_404()
    {
        var cookie = await SesionDeAdministradorAsync();
        var deB = await _escenario.CrearCuentaAsync(
            "60000009", "mesa-b@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes, institucion: _escenario.InstitucionB);

        var otra = await PedirAsync(HttpMethod.Post, $"/admin/personal/{deB.Id}/baja", cookie);
        var inexistente = await PedirAsync(HttpMethod.Post, $"/admin/personal/{Guid.CreateVersion7()}/baja", cookie);

        Assert.Equal(HttpStatusCode.NotFound, otra.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM perfiles_personal WHERE estado = 'de_baja'"));
    }

    // ---------- P077, escenario 15: el administrador no se deja sin acceso (llamadas directas a la API) ----------

    [Fact]
    public async Task El_administrador_no_puede_darse_de_baja_a_si_mismo()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        await _escenario.CrearCuentaAsync("60000005", "otro-admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookie = await _escenario.SesionActivaAsync(administrador);

        var respuesta = await PedirAsync(HttpMethod.Post, $"/admin/personal/{administrador.Id}/baja", cookie);

        await VerificarRechazoAsync(respuesta, "no_puede_actuar_sobre_si_mismo", "personal.baja");
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, cookie));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM perfiles_personal WHERE estado = 'de_baja'"));
    }

    [Theory]
    [InlineData(Roles.Director)]
    [InlineData(Roles.AdministradorDeInstitucion)] // aunque solo cambie el área o repita el rol
    public async Task El_administrador_no_puede_cambiarse_el_rol_ni_el_area_a_si_mismo(string rolNuevo)
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        await _escenario.CrearCuentaAsync("60000005", "otro-admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookie = await _escenario.SesionActivaAsync(administrador);

        var respuesta = await PedirAsync(HttpMethod.Put, $"/admin/personal/{administrador.Id}", cookie, new { rol = rolNuevo });

        await VerificarRechazoAsync(respuesta, "no_puede_actuar_sobre_si_mismo", "personal.modificado");
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{administrador.Id}' AND rol = '{Roles.AdministradorDeInstitucion}'"));
        Assert.Equal(HttpStatusCode.OK, await _escenario.EstadoDeLaSesionAsync(ApoyoDeAcceso.SubdominioA, cookie));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("personal.rol_cambiado"));
    }

    [Fact]
    public async Task No_se_da_de_baja_al_ultimo_administrador_activo()
    {
        var (cookie, ultimo) = await SesionSinContarComoAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, $"/admin/personal/{ultimo.Id}/baja", cookie);

        await VerificarRechazoAsync(respuesta, "ultimo_administrador", "personal.baja");
        Assert.Equal(1, await _escenario.ContarAsync($"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{ultimo.Id}' AND estado = 'activo'"));
    }

    [Fact]
    public async Task No_se_quita_el_rol_de_administrador_al_ultimo_administrador_activo()
    {
        var (cookie, ultimo) = await SesionSinContarComoAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Put, $"/admin/personal/{ultimo.Id}", cookie, new { rol = Roles.Director });

        await VerificarRechazoAsync(respuesta, "ultimo_administrador", "personal.modificado");
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM perfiles_personal WHERE usuario_id = '{ultimo.Id}' AND rol = '{Roles.AdministradorDeInstitucion}'"));
        Assert.Equal(0, await _escenario.EventosDeAuditoriaAsync("personal.rol_cambiado"));
    }

    [Fact]
    public async Task Con_otro_administrador_activo_si_se_puede_dar_de_baja_y_cambiar_el_rol_a_un_administrador()
    {
        var cookie = await SesionDeAdministradorAsync();
        var segundo = await _escenario.CrearCuentaAsync("60000005", "otro-admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var tercero = await _escenario.CrearCuentaAsync("60000006", "tercer-admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);

        var cambio = await PedirAsync(HttpMethod.Put, $"/admin/personal/{segundo.Id}", cookie, new { rol = Roles.Director });
        var baja = await PedirAsync(HttpMethod.Post, $"/admin/personal/{tercero.Id}/baja", cookie);

        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
    }

    /// <summary>
    /// Sesión de un administrador cuyo perfil ya no cuenta como activo (llamada directa: la sesión sigue abierta) frente a la única
    /// persona con el rol activo; así solo se prueba la regla del último administrador, sin la de actuar sobre uno mismo.
    /// </summary>
    private async Task<(string Cookie, CuentaDePrueba Ultimo)> SesionSinContarComoAdministradorAsync()
    {
        var actor = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var ultimo = await _escenario.CrearCuentaAsync("60000005", "ultimo@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookie = await _escenario.SesionActivaAsync(actor);
        await _escenario.EjecutarComoPropietarioAsync($"UPDATE perfiles_personal SET estado = 'invitado' WHERE usuario_id = '{actor.Id}'");
        return (cookie, ultimo);
    }

    private async Task VerificarRechazoAsync(HttpResponseMessage respuesta, string codigo, string accion)
    {
        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        var json = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(codigo, json.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("title").GetString()));
        // El intento rechazado queda auditado con resultado «fallo» y el código como motivo; ningún cambio queda como éxito.
        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = '{accion}' AND resultado = 'fallo' AND motivo = '{codigo}'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE accion = '{accion}' AND resultado = 'exito'"));
    }

    // ---------- escenario 6: permisos ----------

    [Theory]
    [InlineData(null)] // administrado
    [InlineData(Roles.MesaDePartes)]
    [InlineData(Roles.ResponsableDeArea)]
    [InlineData(Roles.Director)]
    public async Task Solo_el_administrador_de_la_institucion_gestiona_areas_y_personal(string? rol)
    {
        var cuenta = await _escenario.CrearCuentaAsync(DniPersonal, "personal@ejemplo.pe", conSegundoFactor: true, rolDePersonal: rol);
        var cookie = await _escenario.SesionActivaAsync(cuenta);

        var area = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre = "Archivo" });
        var areas = await PedirAsync(HttpMethod.Get, "/admin/areas", cookie);
        var invitar = await PedirAsync(HttpMethod.Post, "/admin/personal", cookie, new { nombres = "Lucía Paredes", correo = "lucia@ejemplo.pe", rol = Roles.Director });
        var personal = await PedirAsync(HttpMethod.Get, "/admin/personal", cookie);
        var buscar = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni = DniPersonal });

        Assert.All([area, areas, invitar, personal, buscar], r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        // (el apoyo crea un área propia para el responsable de área: solo se cuenta la que se intentó crear)
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM areas WHERE nombre = 'Archivo'"));
    }

    [Fact]
    public async Task Sin_sesion_las_rutas_de_areas_y_personal_responden_401()
    {
        var areas = await _escenario.PedirAsync(HttpMethod.Get, "/admin/areas", ApoyoDeAcceso.SubdominioA);
        var personal = await _escenario.PedirAsync(HttpMethod.Get, "/admin/personal", ApoyoDeAcceso.SubdominioA);

        Assert.Equal(HttpStatusCode.Unauthorized, areas.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, personal.StatusCode);
    }

    // ---------- escenario 11 (FR-023, FR-048): búsqueda de administrados por DNI ----------

    [Fact]
    public async Task El_administrador_busca_a_un_administrado_por_dni_en_el_cuerpo_y_queda_en_la_auditoria()
    {
        var cookie = await SesionDeAdministradorAsync();
        var administrado = await _escenario.CrearCuentaAsync("70000012", "rosa@ejemplo.pe", conSegundoFactor: true);

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni = "70000012" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        Assert.Equal(administrado.Id, json.GetProperty("usuarioId").GetGuid());
        Assert.Equal("Rosa Quispe", json.GetProperty("nombres").GetString());
        Assert.Equal("****0012", json.GetProperty("dniEnmascarado").GetString());
        Assert.True(json.GetProperty("segundoFactorActivo").GetBoolean());
        Assert.DoesNotContain("70000012", await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("administrado.busqueda_para_restablecimiento"));
    }

    [Fact]
    public async Task La_busqueda_de_un_dni_inexistente_o_de_otra_institucion_responde_404_y_tambien_se_audita()
    {
        var cookie = await SesionDeAdministradorAsync();
        await _escenario.CrearCuentaAsync("70000099", "otra@ejemplo.pe", institucion: _escenario.InstitucionB);

        var inexistente = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni = "70000055" });
        var deOtra = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni = "70000099" });

        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deOtra.StatusCode);
        Assert.Equal(2, await _escenario.EventosDeAuditoriaAsync("administrado.busqueda_para_restablecimiento"));
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("ABCDEFGH")]
    [InlineData("")]
    public async Task La_busqueda_con_un_dni_de_formato_invalido_responde_422(string dni)
    {
        var cookie = await SesionDeAdministradorAsync();

        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal("validacion", await respuesta.CodigoDelProblemaAsync());
    }

    [Fact]
    public async Task El_dni_no_se_acepta_en_la_ruta_ni_en_la_consulta()
    {
        var cookie = await SesionDeAdministradorAsync();
        await _escenario.CrearCuentaAsync("70000012", "rosa@ejemplo.pe");

        var enRuta = await PedirAsync(HttpMethod.Get, "/admin/administrados/70000012", cookie);
        var enConsulta = await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar?dni=70000012", cookie);

        Assert.Equal(HttpStatusCode.NotFound, enRuta.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, enConsulta.StatusCode); // sin cuerpo no hay DNI que buscar
    }

    [Fact]
    public async Task Lo_encontrado_se_restablece_con_la_referencia_de_la_solicitud()
    {
        var cookie = await SesionDeAdministradorAsync();
        var administrado = await _escenario.CrearCuentaAsync("70000012", "rosa@ejemplo.pe", conSegundoFactor: true);
        var encontrado = await EscenarioDeInvitaciones.JsonAsync(
            await PedirAsync(HttpMethod.Post, "/admin/administrados/buscar", cookie, new { dni = "70000012" }));

        var restablecido = await PedirAsync(HttpMethod.Post,
            $"/admin/personal/{encontrado.GetProperty("usuarioId").GetGuid()}/restablecer-segundo-factor", cookie, new { referenciaSolicitud = "Solicitud 2026-0045" });

        Assert.Equal(HttpStatusCode.NoContent, restablecido.StatusCode);
        Assert.Equal(administrado.Id, encontrado.GetProperty("usuarioId").GetGuid());
        Assert.Equal(1, await _escenario.EventosDeAuditoriaAsync("segundo_factor.restablecido_por_administrador"));
    }

    // ---------- apoyo ----------

    private async Task<Guid> CrearAreaAsync(string cookie, string nombre)
    {
        var respuesta = await PedirAsync(HttpMethod.Post, "/admin/areas", cookie, new { nombre });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("id").GetGuid();
    }

    private async Task<string> SesionDeAdministradorAsync()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            DniAdministrador, "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        return await _escenario.SesionActivaAsync(administrador);
    }

    private Task<HttpResponseMessage> PedirAsync(HttpMethod metodo, string ruta, string cookie, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeAcceso.SubdominioA, cuerpo, cookie);
}

/// <summary>T119: la búsqueda de administrados por DNI tiene límite de solicitudes (FR-023, RNF-12).</summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class BusquedaDeAdministradosLimiteTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private EscenarioDeInvitaciones _escenario = null!;

    public async ValueTask InitializeAsync()
        => _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, configuracion =>
        {
            EscenarioDeInvitaciones.SubirLimites(configuracion);
            configuracion["Limites:BusquedaDeAdministradosPorMinuto"] = "3";
        });

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    [Fact]
    public async Task Pasado_el_limite_la_busqueda_responde_429_con_el_codigo_y_la_espera()
    {
        var administrador = await _escenario.CrearCuentaAsync(
            "60000001", "admin@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion);
        var cookie = await _escenario.SesionActivaAsync(administrador);
        var respuestas = new List<HttpResponseMessage>();

        for (var i = 0; i < 4; i++)
        {
            respuestas.Add(await _escenario.PedirAsync(
                HttpMethod.Post, "/admin/administrados/buscar", ApoyoDeAcceso.SubdominioA, new { dni = "70000055" }, cookie));
        }

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], respuestas.Select(r => r.StatusCode));
        Assert.Equal("demasiadas_solicitudes", await respuestas[3].CodigoDelProblemaAsync());
        Assert.True(respuestas[3].Headers.Contains("Retry-After"));
    }
}
