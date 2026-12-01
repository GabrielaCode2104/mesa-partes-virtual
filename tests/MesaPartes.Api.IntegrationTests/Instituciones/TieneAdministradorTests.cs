using System.Net;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Instituciones;

/// <summary>
/// T149 (FR-003, P064) con la API real y PostgreSQL real: la lista, la búsqueda, el registro y la consulta de una institución informan
/// <c>tieneAdministrador</c> con el mismo criterio con el que el reenvío responde <c>409</c> (invitación de administrador ya activada).
/// El contexto de plataforma no lee <c>invitaciones</c> por RLS: la lectura usa la función <c>instituciones_con_administrador</c>.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class TieneAdministradorTests(AccesorioPostgres postgres) : IAsyncLifetime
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

    private Task<HttpResponseMessage> Plataforma(HttpMethod metodo, string ruta, object? cuerpo = null)
        => _escenario.PedirAsync(metodo, ruta, ApoyoDeInstituciones.Plataforma, cuerpo, _super);

    private async Task<(Guid Id, JsonElement Cuerpo)> RegistrarAsync()
    {
        var respuesta = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion(Subdominio));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(respuesta);
        return (cuerpo.GetProperty("id").GetGuid(), cuerpo);
    }

    private async Task ActivarElPrimerAdministradorAsync()
    {
        var token = await _escenario.TokenEnviadoAAsync(Correo);
        await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/codigos", Subdominio, new { token, dni = Dni, celular = Celular });
        var codigoCorreo = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Correo);
        var codigoCelular = await _escenario.UltimoCodigoAsync(CanalDeMensaje.Sms);
        var activar = await _escenario.PedirAsync(HttpMethod.Post, "/invitaciones/activar", Subdominio, new
        {
            token, dni = Dni, celular = Celular, contrasena = EscenarioDeInvitaciones.Contrasena, codigoCorreo, codigoCelular,
        });
        Assert.Equal(HttpStatusCode.Created, activar.StatusCode);
    }

    private async Task<bool> EnLaListaAsync(Guid id)
    {
        var lista = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Get, "/plataforma/instituciones"));
        return lista.GetProperty("instituciones").EnumerateArray().Single(i => i.GetProperty("id").GetGuid() == id).GetProperty("tieneAdministrador").GetBoolean();
    }

    [Fact]
    public async Task Una_institucion_recien_registrada_no_tiene_administrador_y_lo_informa_el_registro_y_la_lista()
    {
        var (id, cuerpo) = await RegistrarAsync();

        Assert.False(cuerpo.GetProperty("tieneAdministrador").GetBoolean());
        Assert.False(await EnLaListaAsync(id));
    }

    [Fact]
    public async Task Reenviar_la_invitacion_sin_usar_no_cambia_el_valor()
    {
        var (id, _) = await RegistrarAsync();

        var reenvio = await Plataforma(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", new { nombres = "Pedro Salas Ramos", correo = "pedro.salas@ejemplo.pe" });

        Assert.Equal(HttpStatusCode.NoContent, reenvio.StatusCode);
        Assert.False(await EnLaListaAsync(id));
    }

    [Fact]
    public async Task Al_activar_la_invitacion_del_administrador_la_lista_la_busqueda_y_la_consulta_dicen_true_y_el_reenvio_responde_409()
    {
        var (id, _) = await RegistrarAsync();
        await ActivarElPrimerAdministradorAsync();

        Assert.True(await EnLaListaAsync(id));

        var busqueda = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Post, "/plataforma/instituciones/buscar", new { termino = Subdominio, pagina = 1 }));
        Assert.True(busqueda.GetProperty("instituciones").EnumerateArray().Single().GetProperty("tieneAdministrador").GetBoolean());

        var consulta = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Get, $"/plataforma/instituciones/{id}"));
        Assert.True(consulta.GetProperty("tieneAdministrador").GetBoolean());

        var edicion = await EscenarioDeInvitaciones.JsonAsync(await Plataforma(HttpMethod.Put, $"/plataforma/instituciones/{id}", new { nombre = "Colegio Nuevo Alfa" }));
        Assert.True(edicion.GetProperty("tieneAdministrador").GetBoolean());

        var reenvio = await Plataforma(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", new { nombres = "Pedro Salas Ramos", correo = "pedro.salas@ejemplo.pe" });
        Assert.Equal(HttpStatusCode.Conflict, reenvio.StatusCode);
        Assert.Equal("institucion_con_administrador", (await EscenarioDeInvitaciones.JsonAsync(reenvio)).GetProperty("codigo").GetString());
    }

    [Fact]
    public async Task Una_institucion_con_administrador_no_cambia_el_valor_de_otra_sin_administrador()
    {
        var (id, _) = await RegistrarAsync();
        var otra = await Plataforma(HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.NuevaInstitucion("colegio-dos", "Colegio Dos", correoAdministrador: "otra@ejemplo.pe"));
        var idOtra = (await EscenarioDeInvitaciones.JsonAsync(otra)).GetProperty("id").GetGuid();

        await ActivarElPrimerAdministradorAsync();

        Assert.True(await EnLaListaAsync(id));
        Assert.False(await EnLaListaAsync(idOtra));
    }

    [Fact]
    public async Task La_respuesta_no_trae_ningun_dato_de_la_persona_administradora()
    {
        var (id, _) = await RegistrarAsync();
        await ActivarElPrimerAdministradorAsync();

        var texto = await (await Plataforma(HttpMethod.Get, "/plataforma/instituciones")).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("\"tieneAdministrador\":true", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Correo, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Dni, texto, StringComparison.Ordinal);
        Assert.DoesNotContain(Celular, texto, StringComparison.Ordinal);
        Assert.NotEqual(Guid.Empty, id);
    }

    [Fact]
    public async Task La_funcion_solo_responde_en_el_contexto_de_plataforma_y_devuelve_solo_identificadores()
    {
        var (id, _) = await RegistrarAsync();
        await ActivarElPrimerAdministradorAsync();

        await using (var plataforma = await _escenario.AbrirComoAplicacionAsync("plataforma", null))
        {
            await using var comando = new NpgsqlCommand("SELECT * FROM instituciones_con_administrador()", plataforma);
            await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, lector.FieldCount);
            Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));
            Assert.Equal(id, lector.GetGuid(0));
            Assert.False(await lector.ReadAsync(TestContext.Current.CancellationToken));
        }

        foreach (var (contexto, institucion) in new (string, Guid?)[] { ("institucion", id), ("", null), ("otro", null) })
        {
            await using var conexion = await _escenario.AbrirComoAplicacionAsync(contexto, institucion);
            await using var comando = new NpgsqlCommand("SELECT * FROM instituciones_con_administrador()", conexion);
            var error = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteReaderAsync(TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    [Fact]
    public async Task Solo_el_rol_de_la_aplicacion_puede_ejecutar_la_funcion()
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT has_function_privilege('mpv_app', 'instituciones_con_administrador()', 'EXECUTE'), " +
            "has_function_privilege('mpv_hangfire', 'instituciones_con_administrador()', 'EXECUTE'), " +
            "has_function_privilege('mpv_cifrado', 'instituciones_con_administrador()', 'EXECUTE'), " +
            "has_function_privilege('public', 'instituciones_con_administrador()', 'EXECUTE')", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await lector.ReadAsync(TestContext.Current.CancellationToken));

        Assert.True(lector.GetBoolean(0));
        Assert.False(lector.GetBoolean(1));
        Assert.False(lector.GetBoolean(2));
        Assert.False(lector.GetBoolean(3));
    }
}
