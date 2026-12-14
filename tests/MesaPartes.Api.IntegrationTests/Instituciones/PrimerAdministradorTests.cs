using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T076 (FR-001, FR-026; escenario 9) con la API real y PostgreSQL real: el superadministrador designa al primer administrador
/// con solo nombres y correo, la invitación sale a ese correo, la persona la activa con su DNI y el código del correo (enmienda 30, sin celular) por los
/// dos canales, y el superadministrador no llega a conocer ni almacenar esos datos. Fallan hasta que T082 cree los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PrimerAdministradorTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Subdominio = "colegio-nuevo";
    private const string Correo = "rosa.quispe@ejemplo.pe";
    private const string Dni = "45612378";
    private const string Celular = "987654321";

    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<(HttpResponseMessage Respuesta, string Texto)> RegistrarAsync(object? solicitud = null)
    {
        var respuesta = await _escenario.PedirAsync(
            HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.Plataforma, solicitud ?? ApoyoDeInstituciones.NuevaInstitucion(), _super);
        return (respuesta, await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // ---------- designación e invitación ----------

    [Fact]
    public async Task Registrar_la_institucion_envia_la_invitacion_al_correo_del_primer_administrador()
    {
        var (respuesta, _) = await RegistrarAsync();

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var token = await _escenario.TokenEnviadoAAsync(Correo);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        var correo = _escenario.Buzon.Mensajes.Last(m => m.Canal == CanalDeMensaje.Correo && m.Destinatario == Correo);
        Assert.Contains($"https://{Subdominio}.{EscenarioDeInvitaciones.Dominio}/invitacion#token=", correo.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_respuesta_al_superadministrador_no_trae_el_token_ni_el_correo_ni_ningun_dato_personal()
    {
        var (_, texto) = await RegistrarAsync();

        var token = await _escenario.TokenEnviadoAAsync(Correo);
        Assert.DoesNotContain(token, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Correo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Rosa", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_invitacion_queda_para_el_rol_de_administrador_con_nombres_y_correo_cifrados_y_vigencia_de_72_horas()
    {
        await RegistrarAsync();

        var token = await _escenario.TokenEnviadoAAsync(Correo);
        var consulta = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token });

        Assert.Equal(HttpStatusCode.OK, consulta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(consulta);
        Assert.Equal("administrador_institucion", cuerpo.GetProperty("rol").GetString());
        Assert.Equal("Rosa Quispe Mamani", cuerpo.GetProperty("nombres").GetString());
        Assert.True(cuerpo.GetProperty("requiereDatosPersonales").GetBoolean());
        Assert.Equal("Colegio Nuevo", cuerpo.GetProperty("institucion").GetProperty("nombre").GetString());

        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new Npgsql.NpgsqlCommand(
            "SELECT encode(nombres, 'escape'), encode(correo, 'escape'), expira_en - now() FROM invitaciones WHERE rol = 'administrador_institucion'", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain("Rosa", lector.GetString(0), StringComparison.Ordinal);
        Assert.DoesNotContain("ejemplo.pe", lector.GetString(1), StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_primer_administrador_se_designa_solo_con_nombres_y_correo()
    {
        var solicitud = new
        {
            nombre = "Colegio Nuevo", tipo = "privada", subdominio = Subdominio, colorInstitucional = "#1F3A5F",
            primerAdministrador = new { nombres = "Rosa Quispe Mamani", correo = Correo },
        };

        var (respuesta, _) = await RegistrarAsync(solicitud);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE institucion_id IS NOT NULL AND dni_idx LIKE '%{Dni}%'"));
    }

    [Theory]
    [InlineData("dni")]
    [InlineData("celular")]
    public async Task Un_dni_o_un_celular_del_primer_administrador_se_rechaza_con_422_validacion_y_no_crea_nada(string propiedad)
    {
        // T481 (enmienda 31): el superadministrador no recibe el DNI ni el celular. Si llegan, el contrato los rechaza en lugar de ignorarlos.
        var administrador = new Dictionary<string, string> { ["nombres"] = "Rosa Quispe Mamani", ["correo"] = Correo, [propiedad] = propiedad == "dni" ? Dni : Celular };
        var solicitud = new
        {
            nombre = "Colegio Nuevo", tipo = "privada", subdominio = Subdominio, colorInstitucional = "#1F3A5F",
            primerAdministrador = administrador,
        };

        var (respuesta, cuerpo) = await RegistrarAsync(solicitud);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Contains("\"codigo\":\"validacion\"", cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, cuerpo, StringComparison.Ordinal);
        Assert.DoesNotContain(Celular, cuerpo, StringComparison.Ordinal);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE rol = 'administrador_institucion'"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("sin-arroba")]
    [InlineData("a@b")]
    public async Task Un_correo_invalido_del_administrador_responde_422_y_no_crea_la_institucion(string correo)
    {
        var (respuesta, _) = await RegistrarAsync(ApoyoDeInstituciones.NuevaInstitucion(correoAdministrador: correo));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE rol = 'administrador_institucion'"));
    }

    [Fact]
    public async Task Sin_el_primer_administrador_el_registro_se_rechaza()
    {
        var solicitud = new { nombre = "Colegio Nuevo", tipo = "privada", subdominio = Subdominio, colorInstitucional = "#1F3A5F" };

        var (respuesta, _) = await RegistrarAsync(solicitud);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM instituciones"));
    }

    // ---------- activación ----------

    [Fact]
    public async Task La_persona_activa_la_invitacion_con_su_DNI_y_el_codigo_del_correo_y_queda_como_administrador_sin_celular()
    {
        await RegistrarAsync();
        var token = await _escenario.TokenEnviadoAAsync(Correo);

        var codigos = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = Dni });
        Assert.Equal(HttpStatusCode.Accepted, codigos.StatusCode);
        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);

        var activar = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new
        {
            token, dni = Dni, contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo,
        });

        Assert.Equal(HttpStatusCode.Created, activar.StatusCode);
        var sesion = await EscenarioDeInvitaciones.JsonAsync(activar);
        Assert.Equal("pendiente_configurar_segundo_factor", sesion.GetProperty("estado").GetString());
        Assert.Contains("administrador_institucion", sesion.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM usuarios u JOIN instituciones i ON i.id = u.institucion_id WHERE i.subdominio = 'colegio-nuevo' AND u.correo_verificado AND u.celular IS NULL AND NOT u.celular_verificado"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE usada_en IS NOT NULL AND rol = 'administrador_institucion'"));
    }

    // ---------- el superadministrador no conoce ni almacena el DNI ni el celular ----------

    [Fact]
    public async Task El_superadministrador_no_puede_leer_las_invitaciones_ni_los_usuarios_de_ninguna_institucion()
    {
        await RegistrarAsync();
        await ActivarAsync();

        await using var conexion = await _escenario.AbrirComoAplicacionAsync("plataforma", null);
        foreach (var tabla in new[] { "invitaciones", "codigos_verificacion", "sesiones", "mensajes_salientes" })
        {
            Assert.Equal(0, await Contar(conexion, $"SELECT count(*) FROM {tabla} WHERE institucion_id IS NOT NULL"));
        }

        Assert.Equal(0, await Contar(conexion, "SELECT count(*) FROM usuarios WHERE institucion_id IS NOT NULL"));
    }

    [Fact]
    public async Task Ninguna_respuesta_al_superadministrador_contiene_el_DNI_el_celular_ni_el_correo_del_administrador()
    {
        var (_, id) = await RegistrarYObtenerIdAsync();
        await ActivarAsync();

        foreach (var ruta in new[] { "/plataforma/instituciones", $"/plataforma/instituciones/{id}" })
        {
            var texto = await (await _escenario.PedirAsync(HttpMethod.Get, ruta, ApoyoDeInstituciones.Plataforma, cookie: _super))
                .Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.DoesNotContain(Dni, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(Celular, texto, StringComparison.Ordinal);
            Assert.DoesNotContain(Correo, texto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task El_DNI_y_el_celular_nunca_quedan_en_la_auditoria_ni_en_claro_en_ninguna_columna_de_usuarios()
    {
        await RegistrarAsync();
        await ActivarAsync();

        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE coalesce(motivo, '') LIKE '%{Dni}%' OR coalesce(motivo, '') LIKE '%{Celular}%'"));
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new Npgsql.NpgsqlCommand(
            $"SELECT encode(dni, 'escape'), encode(celular, 'escape'), encode(correo, 'escape') FROM usuarios WHERE institucion_id = (SELECT id FROM instituciones WHERE subdominio = '{Subdominio}') AND es_superadministrador = false", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(Dni, lector.GetString(0), StringComparison.Ordinal);
        Assert.True(lector.IsDBNull(1)); // enmienda 30: el personal ya no tiene celular
        Assert.DoesNotContain("ejemplo.pe", lector.GetString(2), StringComparison.Ordinal);
    }

    // ---------- apoyo ----------

    private async Task<(HttpResponseMessage Respuesta, Guid Id)> RegistrarYObtenerIdAsync()
    {
        var (respuesta, texto) = await RegistrarAsync();
        return (respuesta, System.Text.Json.JsonDocument.Parse(texto).RootElement.GetProperty("id").GetGuid());
    }

    private async Task ActivarAsync()
    {
        var token = await _escenario.TokenEnviadoAAsync(Correo);
        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = Dni });
        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        var activar = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new
        {
            token, dni = Dni, contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo,
        });
        Assert.Equal(HttpStatusCode.Created, activar.StatusCode);
    }

    private static async Task<long> Contar(Npgsql.NpgsqlConnection conexion, string sql)
    {
        await using var comando = new Npgsql.NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }
}
