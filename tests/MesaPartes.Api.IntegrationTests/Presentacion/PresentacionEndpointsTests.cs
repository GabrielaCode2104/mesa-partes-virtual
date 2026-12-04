using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Api.IntegrationTests.Soporte;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Almacenamiento;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Presentacion;

/// <summary>
/// T241 (FR-207 a FR-214): endpoints de la presentación con la API real, PostgreSQL y el almacén de documentos en memoria.
/// Fallan hasta que T249, T250 y T252 creen los casos de uso, el almacén cifrado y los controladores.
/// </summary>
[Collection(ColeccionPostgres.Nombre)]
public sealed class PresentacionEndpointsTests(AccesorioPostgres postgres) : IAsyncLifetime
{
    private const string Sub = ApoyoDeAcceso.SubdominioA;
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 solicitud firmada de Rosa Quispe");

    private EscenarioDeInvitaciones _escenario = null!;
    private Guid _tramite;
    private string _cookie = null!;
    private CuentaDePrueba _rosa = null!;

    public async ValueTask InitializeAsync()
    {
        _escenario = await EscenarioDeInvitaciones.CrearAsync(postgres, c =>
        {
            EscenarioDeInvitaciones.SubirLimites(c);
            c["Documentos:Almacen"] = "Memoria";
        });
        (_tramite, _) = await SiembraDePresentacion.SembrarTramiteActivoAsync(_escenario, Sub, null, "60000001", "admin@ejemplo.pe");
        (_rosa, _cookie) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40123456", "rosa@ejemplo.pe");
    }

    public async ValueTask DisposeAsync() => await _escenario.DisposeAsync();

    private AlmacenDeDocumentosEnMemoria Almacen => _escenario.Servicios.GetRequiredService<AlmacenDeDocumentosEnMemoria>();

    private async Task<JsonElement> CrearBorradorAsync(string? cookie = null, object? cuerpo = null)
    {
        var respuesta = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub,
            cuerpo ?? new { tramiteId = _tramite, paraQuien = "propio", condicionPropia = new { situacion = "exalumno", anioEgreso = 2019 } },
            cookie ?? _cookie);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return await EscenarioDeInvitaciones.JsonAsync(respuesta);
    }

    private static Guid Requisito(JsonElement borrador, string texto)
        => borrador.GetProperty("requisitos").EnumerateArray().Single(r => r.GetProperty("texto").GetString() == texto).GetProperty("id").GetGuid();

    private async Task<(Guid Borrador, Guid Adjunto)> BorradorConSolicitudAsync()
    {
        var borrador = await CrearBorradorAsync();
        var id = borrador.GetProperty("id").GetGuid();
        var subida = await SiembraDePresentacion.SubirAsync(_escenario, Sub, _cookie, id, Requisito(borrador, "Solicitud firmada"), Pdf);
        Assert.Equal(HttpStatusCode.Created, subida.StatusCode);
        return (id, (await EscenarioDeInvitaciones.JsonAsync(subida)).GetProperty("id").GetGuid());
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage respuesta)
        => (await EscenarioDeInvitaciones.JsonAsync(respuesta)).GetProperty("codigo").GetString();

    // ---------- borrador ----------

    [Fact]
    public async Task Crear_y_leer_el_borrador_para_mi_sin_la_carta_poder()
    {
        var creado = await CrearBorradorAsync();
        var id = creado.GetProperty("id").GetGuid();

        var leido = await _escenario.PedirAsync(HttpMethod.Get, $"/presentaciones/borradores/{id}", Sub, cookie: _cookie);

        Assert.Equal(HttpStatusCode.OK, leido.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(leido);
        Assert.Equal("propio", cuerpo.GetProperty("paraQuien").GetString());
        Assert.Equal("propio", cuerpo.GetProperty("relacion").GetString());
        Assert.Equal(["Solicitud firmada"], cuerpo.GetProperty("requisitos").EnumerateArray().Select(r => r.GetProperty("texto").GetString()));
        Assert.Equal("Constancia de estudios", cuerpo.GetProperty("tramite").GetProperty("nombre").GetString());
        Assert.Equal(_escenario.Reloj.AhoraUtc.AddHours(24), cuerpo.GetProperty("expiraEn").GetDateTimeOffset());
    }

    [Fact]
    public async Task Como_apoderado_se_pide_la_carta_poder_y_un_dni_igual_al_propio_es_422()
    {
        var apoderado = await CrearBorradorAsync(cuerpo: new
        {
            tramiteId = _tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Luis Quispe Ramos", dni = "71234567", situacion = "estudiante", grado = "3.º de secundaria" },
            relacion = "apoderado",
        });
        var mismoDni = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub, new
        {
            tramiteId = _tramite,
            paraQuien = "representacion",
            beneficiario = new { nombres = "Luis Quispe Ramos", dni = _rosa.Dni, situacion = "estudiante", grado = "3.º" },
            relacion = "madre",
        }, _cookie);

        Assert.Contains("Carta poder simple", apoderado.GetProperty("requisitos").EnumerateArray().Select(r => r.GetProperty("texto").GetString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mismoDni.StatusCode);
        Assert.Equal("dni_igual_al_solicitante", await CodigoAsync(mismoDni));
    }

    [Fact]
    public async Task Sin_casilla_no_se_puede_presentar_y_el_borrador_de_otro_es_404()
    {
        var sinCasilla = await _escenario.CrearCuentaAsync("40999999", "sin@ejemplo.pe");
        var cookieSinCasilla = await _escenario.SesionActivaAsync(sinCasilla);
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40888888", "otro@ejemplo.pe");
        var id = (await CrearBorradorAsync()).GetProperty("id").GetGuid();

        var prohibido = await _escenario.PedirAsync(HttpMethod.Post, "/presentaciones/borradores", Sub,
            new { tramiteId = _tramite, paraQuien = "propio", condicionPropia = new { situacion = "exalumno", anioEgreso = 2019 } }, cookieSinCasilla);
        var ajeno = await _escenario.PedirAsync(HttpMethod.Get, $"/presentaciones/borradores/{id}", Sub, cookie: cookieDeOtro);

        Assert.Equal(HttpStatusCode.Forbidden, prohibido.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
    }

    [Fact]
    public async Task Volver_a_un_borrador_ya_enviado_es_409_borrador_ya_enviado_con_el_expediente_y_para_otro_sigue_404()
    {
        // T371 (enmienda 9, FR-285).
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40888888", "otro@ejemplo.pe");
        var (borrador, _) = await BorradorConSolicitudAsync();
        var envio = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, Guid.NewGuid());
        var expediente = await EscenarioDeInvitaciones.JsonAsync(envio);

        var propio = await _escenario.PedirAsync(HttpMethod.Get, $"/presentaciones/borradores/{borrador}", Sub, cookie: _cookie);
        var ajeno = await _escenario.PedirAsync(HttpMethod.Get, $"/presentaciones/borradores/{borrador}", Sub, cookie: cookieDeOtro);

        Assert.Equal(HttpStatusCode.Conflict, propio.StatusCode);
        var problema = await EscenarioDeInvitaciones.JsonAsync(propio);
        Assert.Equal("borrador_ya_enviado", problema.GetProperty("codigo").GetString());
        Assert.Equal(expediente.GetProperty("id").GetGuid(), problema.GetProperty("expedienteId").GetGuid());
        Assert.Equal(expediente.GetProperty("numero").GetString(), problema.GetProperty("numero").GetString());
        Assert.Equal(HttpStatusCode.NotFound, ajeno.StatusCode);
        Assert.Equal("no_encontrado", await CodigoAsync(ajeno));
    }

    // ---------- adjuntos ----------

    [Fact]
    public async Task El_documento_se_guarda_cifrado_y_no_se_descifra_con_otro_identificador()
    {
        var (_, adjuntoId) = await BorradorConSolicitudAsync();

        var (clave, sobre) = Assert.Single(Almacen.Objetos);
        Assert.Contains(adjuntoId.ToString("D"), clave, StringComparison.Ordinal);
        Assert.Equal(-1, sobre.AsSpan().IndexOf(Encoding.ASCII.GetBytes("Rosa Quispe")));
        Assert.Equal(-1, sobre.AsSpan().IndexOf("%PDF"u8));

        await using var ambito = _escenario.Ambito(_escenario.InstitucionA);
        var protector = ambito.ServiceProvider.GetRequiredService<IProtectorDeDatos>();
        Assert.Equal(Pdf, protector.DescifrarBytes(sobre, "adjuntos", "contenido", adjuntoId));
        Assert.ThrowsAny<CryptographicException>(() => protector.DescifrarBytes(sobre, "adjuntos", "contenido", Guid.NewGuid()));
    }

    [Fact]
    public async Task Un_archivo_de_otro_tipo_es_415_uno_de_mas_de_5_MB_es_413_y_el_undecimo_es_413()
    {
        var borrador = await CrearBorradorAsync();
        var id = borrador.GetProperty("id").GetGuid();
        var requisito = Requisito(borrador, "Solicitud firmada");

        var otroTipo = await SiembraDePresentacion.SubirAsync(_escenario, Sub, _cookie, id, requisito, Encoding.ASCII.GetBytes("MZ ejecutable"));
        var grande = new byte[5 * 1024 * 1024 + 1];
        "%PDF-"u8.CopyTo(grande);
        var demasiadoGrande = await SiembraDePresentacion.SubirAsync(_escenario, Sub, _cookie, id, requisito, grande);
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await SiembraDePresentacion.SubirAsync(_escenario, Sub, _cookie, id, requisito, Pdf)).StatusCode);
        }

        var undecimo = await SiembraDePresentacion.SubirAsync(_escenario, Sub, _cookie, id, requisito, Pdf);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, otroTipo.StatusCode);
        Assert.Equal("archivo_no_permitido", await CodigoAsync(otroTipo));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, demasiadoGrande.StatusCode);
        Assert.Equal("archivo_demasiado_grande", await CodigoAsync(demasiadoGrande));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, undecimo.StatusCode);
        Assert.Equal("limite_de_archivos", await CodigoAsync(undecimo));
        Assert.Equal(10, Almacen.Objetos.Count);
    }

    [Fact]
    public async Task Quitar_un_documento_es_204_y_quitarlo_otra_vez_es_404()
    {
        var (borrador, adjunto) = await BorradorConSolicitudAsync();

        var quitado = await _escenario.PedirAsync(HttpMethod.Delete, $"/presentaciones/borradores/{borrador}/adjuntos/{adjunto}", Sub, cookie: _cookie);
        var otraVez = await _escenario.PedirAsync(HttpMethod.Delete, $"/presentaciones/borradores/{borrador}/adjuntos/{adjunto}", Sub, cookie: _cookie);

        Assert.Equal(HttpStatusCode.NoContent, quitado.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otraVez.StatusCode);
        Assert.Empty(Almacen.Objetos);
    }

    // ---------- envío ----------

    [Fact]
    public async Task Enviar_crea_el_expediente_y_el_reintento_con_la_misma_clave_devuelve_200_con_el_mismo()
    {
        var (borrador, _) = await BorradorConSolicitudAsync();
        var clave = Guid.NewGuid();

        var primero = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, clave);
        var reintento = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, clave);

        Assert.Equal(HttpStatusCode.Created, primero.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reintento.StatusCode);
        var cuerpo = await EscenarioDeInvitaciones.JsonAsync(primero);
        Assert.Equal("2026-000001", cuerpo.GetProperty("numero").GetString());
        Assert.Equal("en_revision", cuerpo.GetProperty("estado").GetString());
        Assert.False(cuerpo.GetProperty("debePagar").GetBoolean());
        Assert.Equal(cuerpo.GetProperty("id").GetGuid(), (await EscenarioDeInvitaciones.JsonAsync(reintento)).GetProperty("id").GetGuid());
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM expedientes"));
        Assert.Equal(1, await _escenario.ContarAsync("SELECT count(*) FROM constancias"));
    }

    [Fact]
    public async Task Sin_clave_de_solicitud_es_400_sin_declaracion_es_422_y_sin_documento_es_422()
    {
        var (borrador, _) = await BorradorConSolicitudAsync();
        var sinDocumento = (await CrearBorradorAsync()).GetProperty("id").GetGuid();

        var sinClave = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, null);
        var sinDeclaracion = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, Guid.NewGuid(), declaracion: false);
        var faltante = await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, sinDocumento, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, sinClave.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinDeclaracion.StatusCode);
        Assert.Equal("declaracion_requerida", await CodigoAsync(sinDeclaracion));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, faltante.StatusCode);
        Assert.Equal("requisito_faltante", await CodigoAsync(faltante));
        Assert.Equal(0, await _escenario.ContarAsync("SELECT count(*) FROM expedientes"));
    }

    // ---------- descarga ----------

    [Fact]
    public async Task Descargan_el_solicitante_y_la_mesa_de_partes_y_otro_administrado_recibe_404()
    {
        var (borrador, adjunto) = await BorradorConSolicitudAsync();
        var expediente = (await EscenarioDeInvitaciones.JsonAsync(
            await SiembraDePresentacion.EnviarAsync(_escenario, Sub, _cookie, borrador, Guid.NewGuid()))).GetProperty("id").GetGuid();
        var mesa = await _escenario.CrearCuentaAsync("60000003", "mesa@ejemplo.pe", conSegundoFactor: true, rolDePersonal: Roles.MesaDePartes);
        var cookieDeMesa = await _escenario.SesionActivaAsync(mesa);
        var (_, cookieDeOtro) = await SiembraDePresentacion.AdministradoConCasillaAsync(_escenario, _escenario.InstitucionA, "40888888", "otro@ejemplo.pe");
        var ruta = $"/expedientes/{expediente}/adjuntos/{adjunto}/contenido";

        var delSolicitante = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: _cookie);
        var deMesa = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: cookieDeMesa);
        var deOtro = await _escenario.PedirAsync(HttpMethod.Get, ruta, Sub, cookie: cookieDeOtro);

        Assert.Equal(HttpStatusCode.OK, delSolicitante.StatusCode);
        Assert.Equal(Pdf, await delSolicitante.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal("application/pdf", delSolicitante.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", delSolicitante.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("nosniff", delSolicitante.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(delSolicitante.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.OK, deMesa.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deOtro.StatusCode);
        Assert.Equal(2, await _escenario.ContarAsync("SELECT count(*) FROM auditoria WHERE accion = 'adjunto.descargado' AND resultado = 'exito'"));
    }
}
