using System.Net;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T143 (FR-001, P042) con la API real y PostgreSQL real: el superadministrador reenvía la invitación del primer administrador de
/// una institución que aún no tiene administrador (correo equivocado, invitación vencida o registro incompleto). La invitación
/// anterior queda invalidada, la nueva se activa de punta a punta, y con un administrador ya activo se rechaza.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ReenvioDeInvitacionTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Subdominio = "colegio-nuevo";
    private const string CorreoOriginal = "rosa.quispe@ejemplo.pe";
    private const string CorreoNuevo = "pedro.salas@ejemplo.pe";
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

    private Task<HttpResponseMessage> Plataforma(HttpMethod metodo, string ruta, object? cuerpo = null, string? cookie = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeInstituciones.Plataforma, cuerpo, cookie ?? _super);

    private async Task<Guid> RegistrarAsync()
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion());
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("id").GetGuid();
    }

    private Task<HttpResponseMessage> ReenviarAsync(Guid id, string nombres = "Pedro Salas Ramos", string correo = CorreoNuevo, string? cookie = null)
        => Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", new { nombres, correo }, cookie);

    private async Task ActivarAsync(string token, string correo)
    {
        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = Dni });
        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        var activar = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new
        {
            token, dni = Dni, contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo,
        });
        Assert.Equal(HttpStatusCode.Created, activar.StatusCode);
        Assert.NotEmpty(correo);
    }

    [Fact]
    public async Task Reenviar_manda_una_invitacion_nueva_al_correo_indicado_y_la_anterior_deja_de_valer()
    {
        var id = await RegistrarAsync();
        var tokenAnterior = await _escenario.TokenEnviadoAAsync(CorreoOriginal);

        var respuesta = await ReenviarAsync(id);

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        var tokenNuevo = await _escenario.TokenEnviadoAAsync(CorreoNuevo);
        Assert.NotEqual(tokenAnterior, tokenNuevo);
        var anterior = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token = tokenAnterior });
        var nueva = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token = tokenNuevo });
        Assert.Equal(HttpStatusCode.NotFound, anterior.StatusCode);
        Assert.Equal("invitacion_invalida", (await EscenarioDeInvitaciones.JsonAsync(anterior)).GetProperty("codigo").GetString());
        Assert.Equal(HttpStatusCode.OK, nueva.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(nueva);
        Assert.Equal("administrador_institucion", cuerpo.GetProperty("rol").GetString());
        Assert.Equal("Pedro Salas Ramos", cuerpo.GetProperty("nombres").GetString());
    }

    [Fact]
    public async Task La_invitacion_reenviada_se_activa_de_punta_a_punta_y_deja_a_la_persona_como_administradora()
    {
        var id = await RegistrarAsync();
        await ReenviarAsync(id);
        var token = await _escenario.TokenEnviadoAAsync(CorreoNuevo);

        await ActivarAsync(token, CorreoNuevo);

        Assert.Equal(1, await _escenario.ContarAsync(
            "SELECT count(*) FROM usuarios u JOIN instituciones i ON i.id = u.institucion_id WHERE i.subdominio = 'colegio-nuevo'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE usada_en IS NOT NULL AND rol = 'administrador_institucion'"));
    }

    [Fact]
    public async Task Una_institucion_que_quedo_sin_invitacion_por_un_registro_incompleto_se_recupera_reenviando()
    {
        // Registro incompleto: la institución está confirmada pero la segunda fase no dejó ninguna invitación.
        var id = Guid.CreateVersion7();
        await _escenario.EjecutarComoPropietarioAsync($"""
            INSERT INTO instituciones (id, nombre, tipo, subdominio, estado, color_institucional, creada_en, actualizada_en)
            VALUES ('{id}', 'Colegio Nuevo', 'privada', '{Subdominio}', 'activa', '#1F3A5F', now(), now());
            """);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones WHERE institucion_id = '{id}'"));

        var respuesta = await ReenviarAsync(id);

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        await ActivarAsync(await _escenario.TokenEnviadoAAsync(CorreoNuevo), CorreoNuevo);
    }

    [Fact]
    public async Task Con_un_administrador_ya_activo_el_reenvio_responde_409_y_no_crea_ninguna_invitacion()
    {
        var id = await RegistrarAsync();
        await ActivarAsync(await _escenario.TokenEnviadoAAsync(CorreoOriginal), CorreoOriginal);
        var antes = await _escenario.ContarAsync("SELECT count(*) FROM invitaciones");

        var respuesta = await ReenviarAsync(id);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("institucion_con_administrador", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
        Assert.Equal(antes, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones"));
    }

    [Fact]
    public async Task Una_institucion_desactivada_responde_409_institucion_no_disponible()
    {
        var id = await RegistrarAsync();
        await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{id}/desactivar");

        var respuesta = await ReenviarAsync(id);

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal("institucion_no_disponible", (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Una_institucion_inexistente_responde_404()
    {
        var respuesta = await ReenviarAsync(Guid.CreateVersion7());

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("R", "rosa@ejemplo.pe")]
    [InlineData("Rosa Quispe", "sin-arroba")]
    public async Task Nombres_o_correo_invalidos_responden_422_y_no_cambian_la_invitacion_vigente(string nombres, string correo)
    {
        var id = await RegistrarAsync();
        var token = await _escenario.TokenEnviadoAAsync(CorreoOriginal);

        var respuesta = await ReenviarAsync(id, nombres, correo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/consultar", Subdominio, new { token })).StatusCode);
    }

    [Fact]
    public async Task El_reenvio_solo_recibe_nombres_y_correo_y_nunca_guarda_el_DNI_ni_el_celular()
    {
        var id = await RegistrarAsync();

        var respuesta = await Plataforma(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion",
            new { nombres = "Pedro Salas Ramos", correo = CorreoNuevo });

        Assert.Equal(HttpStatusCode.NoContent, respuesta.StatusCode);
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM usuarios WHERE institucion_id = '{id}'"));
    }

    [Theory]
    [InlineData("dni")]
    [InlineData("celular")]
    public async Task Un_dni_o_un_celular_en_el_reenvio_se_rechaza_con_422_validacion_y_no_reenvia_ni_audita(string propiedad)
    {
        // T481 (enmienda 31): el contrato los rechaza en lugar de ignorarlos.
        var id = await RegistrarAsync();
        var invitacionesAntes = await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE rol = 'administrador_institucion'");
        var cuerpo = new Dictionary<string, string>
        {
            ["nombres"] = "Pedro Salas Ramos", ["correo"] = CorreoNuevo, [propiedad] = propiedad == "dni" ? Dni : Celular,
        };

        var respuesta = await Plataforma(HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", cuerpo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"codigo\":\"validacion\"", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Celular, texto, StringComparison.Ordinal);
        Assert.Equal(invitacionesAntes, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE rol = 'administrador_institucion'"));
        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM auditoria WHERE motivo = 'reenvio_invitacion_administrador' AND entidad_id = '{id}'"));
    }

    [Fact]
    public async Task El_reenvio_queda_en_la_auditoria_sin_datos_personales()
    {
        var id = await RegistrarAsync();

        await ReenviarAsync(id);

        Assert.Equal(1, await _escenario.ContarAsync(
            $"SELECT count(*) FROM auditoria WHERE accion = 'institucion.editada' AND entidad_id = '{id}' AND motivo = 'reenvio_invitacion_administrador'"));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE coalesce(motivo, '') ILIKE '%pedro%' OR coalesce(motivo, '') ILIKE '%ejemplo.pe%'"));
    }

    [Fact]
    public async Task Solo_el_superadministrador_con_sesion_activa_puede_reenviar()
    {
        var id = await RegistrarAsync();
        var personal = await _escenario.IniciarSesionDeInstitucionAsync(_escenario.InstitucionA, Roles.AdministradorDeInstitucion);

        var sinSesion = await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", ApoyoDeInstituciones.Plataforma,
            new { nombres = "Pedro Salas", correo = CorreoNuevo });
        var deInstitucion = await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", "invita-a",
            new { nombres = "Pedro Salas", correo = CorreoNuevo }, personal);

        Assert.Equal(HttpStatusCode.Unauthorized, sinSesion.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deInstitucion.StatusCode);
    }
}
