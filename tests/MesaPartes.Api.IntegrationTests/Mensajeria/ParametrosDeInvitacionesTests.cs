using System.Text;
using System.Text.RegularExpressions;
using MesaPartes.Api.IntegrationTests.Instituciones;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MesaPartes.Api.IntegrationTests.Mensajeria;

/// <summary>
/// R-08, R-21, RNF-12: el mensaje con el enlace de activación (que lleva el token de un solo uso) queda cifrado en la bandeja de
/// salida y, una vez enviado, su token se borra. Vale para la invitación del primer administrador de una institución, su reenvío y
/// las invitaciones de los superadministradores iniciales. Del token solo se guarda el hash en la tabla de invitaciones.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class ParametrosDeInvitacionesTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string CorreoDelAdministrador = "rosa.quispe@ejemplo.pe";
    private const string CorreosIniciales = "Ana Torres Ríos <ana.torres@plataforma.pe>, beto.salas@plataforma.pe";

    private EscenarioDeInvitaciones _escenario = null!;
    private string _super = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres);
        (_, _super) = await _escenario.IniciarSesionDeSuperadministradorAsync();
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private async Task<HttpResponseMessage> RegistrarAsync()
        => await _escenario.PedirAsync(
            HttpMethod.Post, "/plataforma/instituciones", ApoyoDeInstituciones.Plataforma, ApoyoDeInstituciones.NuevaInstitucion(), _super);

    private async Task<List<(byte[] Destinatario, byte[]? Parametros, string Estado)>> LeerInvitacionesAsync()
    {
        await using var conexion = await _escenario.AbrirComoPropietarioAsync();
        await using var comando = new NpgsqlCommand("SELECT destinatario, parametros, estado FROM mensajes_salientes WHERE plantilla = 'invitacion' ORDER BY creado_en", conexion);
        await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var filas = new List<(byte[], byte[]?, string)>();
        while (await lector.ReadAsync(TestContext.Current.CancellationToken))
        {
            filas.Add(((byte[])lector[0], lector.IsDBNull(1) ? null : (byte[])lector[1], lector.GetString(2)));
        }

        return filas;
    }

    private static bool Contiene(byte[] datos, string texto) => datos.AsSpan().IndexOf(Encoding.UTF8.GetBytes(texto)) >= 0;

    // ---------- invitación del primer administrador ----------

    [Fact]
    public async Task El_mensaje_del_primer_administrador_queda_cifrado_mientras_espera_su_envio()
    {
        await RegistrarAsync(); // todavía no se ejecuta el trabajo de envío: el mensaje espera en la cola

        var mensaje = Assert.Single(await LeerInvitacionesAsync());
        Assert.Equal("pendiente", mensaje.Estado);
        Assert.NotNull(mensaje.Parametros);

        // El contenido se descifra correctamente: el destinatario y los parámetros completos. El mensaje lo encola el contexto de
        // plataforma (el superadministrador registra la institución), así que se lee en ese ámbito.
        string correoDescifrado, parametrosDescifrados;
        await using (var ambito = _escenario.Ambito(null))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            var guardado = await db.Set<MensajeSaliente>().AsNoTracking()
                .SingleAsync(m => m.Plantilla == "invitacion", TestContext.Current.CancellationToken);
            correoDescifrado = guardado.DestinatarioEnClaro!;
            parametrosDescifrados = guardado.ParametrosEnClaro!;
        }

        Assert.Equal(CorreoDelAdministrador, correoDescifrado);
        Assert.Contains("Colegio Nuevo", parametrosDescifrados, StringComparison.Ordinal);
        var token = Regex.Match(parametrosDescifrados, "#token=([A-Za-z0-9_-]{43})").Groups[1].Value;
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);

        // Y lo guardado en la base no contiene ese texto plano COMPLETO (correo, token, enlace y nombre de la institución). Se buscan
        // cadenas largas y exactas, nunca bytes sueltos: un solo byte como «@» puede aparecer por azar en cualquier texto cifrado.
        foreach (var plano in new[] { CorreoDelAdministrador, token, $"#token={token}", "Colegio Nuevo", parametrosDescifrados })
        {
            Assert.False(Contiene(mensaje.Parametros!, plano), $"Los parámetros cifrados contienen en claro «{plano[..Math.Min(12, plano.Length)]}…».");
            Assert.False(Contiene(mensaje.Destinatario, plano), $"El destinatario cifrado contiene en claro «{plano[..Math.Min(12, plano.Length)]}…».");
        }
    }

    [Fact]
    public async Task Tras_enviar_la_invitacion_del_primer_administrador_su_token_se_borra_de_la_cola()
    {
        await RegistrarAsync();

        var token = await _escenario.TokenEnviadoAAsync(CorreoDelAdministrador);

        // El correo sí salió con el enlace (el buzón de pruebas lo capturó)...
        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        // ...pero en la cola no queda ningún parámetro, ni en claro ni cifrado.
        var mensaje = Assert.Single(await LeerInvitacionesAsync());
        Assert.Equal("enviado", mensaje.Estado);
        Assert.Null(mensaje.Parametros);
        Assert.False(Contiene(mensaje.Destinatario, "ejemplo.pe"));
    }

    [Fact]
    public async Task Tras_enviar_el_reenvio_tampoco_queda_el_token_en_la_cola()
    {
        var respuesta = await RegistrarAsync();
        var id = (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("id").GetGuid();
        await _escenario.PedirAsync(
            HttpMethod.Post, $"/plataforma/instituciones/{id}/administrador/reenviar-invitacion", ApoyoDeInstituciones.Plataforma,
            new { nombres = "Pedro Salas Ramos", correo = "pedro.salas@ejemplo.pe" }, _super);

        await _escenario.TokenEnviadoAAsync("pedro.salas@ejemplo.pe");

        var mensajes = await LeerInvitacionesAsync();
        Assert.Equal(2, mensajes.Count);
        Assert.All(mensajes, m =>
        {
            Assert.Equal("enviado", m.Estado);
            Assert.Null(m.Parametros);
        });
    }

    [Fact]
    public async Task El_token_de_la_invitacion_solo_se_guarda_como_hash()
    {
        await RegistrarAsync();
        var token = await _escenario.TokenEnviadoAAsync(CorreoDelAdministrador);

        Assert.Equal(0, await _escenario.ContarAsync($"SELECT count(*) FROM invitaciones WHERE token_hash = '{token}'"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM invitaciones WHERE length(token_hash) > 0 AND rol = 'administrador_institucion'"));
    }

    // ---------- invitaciones de los superadministradores iniciales ----------

    [Fact]
    public async Task Los_mensajes_de_los_superadministradores_iniciales_quedan_cifrados_y_su_token_se_borra_tras_el_envio()
    {
        // La plataforma ya tiene un superadministrador por la sesión de la prueba: se usa una base limpia.
        await using var limpio = await EscenarioDeInvitaciones.CrearAsync(postgres);
        var resultado = await limpio.ConfigurarPlataformaAsync(CorreosIniciales);
        Assert.True(resultado.EsExito, resultado.Error?.Codigo);

        await using (var conexion = await limpio.AbrirComoPropietarioAsync())
        {
            await using var comando = new NpgsqlCommand("SELECT destinatario, parametros FROM mensajes_salientes WHERE plantilla = 'invitacion'", conexion);
            await using var lector = await comando.ExecuteReaderAsync(TestContext.Current.CancellationToken);
            var cantidad = 0;
            while (await lector.ReadAsync(TestContext.Current.CancellationToken))
            {
                cantidad++;
                Assert.False(Contiene((byte[])lector[0], "plataforma.pe"));
                Assert.False(Contiene((byte[])lector[1], "token="));
                Assert.False(Contiene((byte[])lector[1], "https://"));
            }

            Assert.Equal(2, cantidad);
        }

        var token = await limpio.TokenEnviadoAAsync("beto.salas@plataforma.pe");

        Assert.Matches("^[A-Za-z0-9_-]{43}$", token);
        Assert.Equal(2, await limpio.ContarAsync("SELECT count(*) FROM mensajes_salientes WHERE plantilla = 'invitacion' AND estado = 'enviado' AND parametros IS NULL"));
        Assert.Equal(0, await limpio.ContarAsync($"SELECT count(*) FROM invitaciones_plataforma WHERE token_hash = '{token}'"));
    }
}
