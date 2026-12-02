using System.Net;
using MesaPartes.Api.IntegrationTests.Autenticacion;
using MesaPartes.Api.IntegrationTests.Invitaciones;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Expedientes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Api.IntegrationTests.Presentacion;

/// <summary>
/// Apoyo de las pruebas de la presentación (T242, T243): siembra un trámite con costo en una institución y presenta expedientes
/// en la transacción real (contador por institución y año, expediente y movimiento), como lo hará el caso de uso de T249.
/// </summary>
internal static class SiembraDePresentacion
{
    /// <summary>Crea un administrador, un área y un trámite «Constancia» de S/ 15.00 (inactivo: no necesita horario).</summary>
    public static async Task<Guid> SembrarTramiteAsync(EscenarioDeInvitaciones escenario, string subdominio, Guid? institucion, string dni, string correo)
    {
        var cuenta = await escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: institucion);
        var cookie = await escenario.SesionActivaAsync(cuenta);

        var area = await escenario.PedirAsync(HttpMethod.Post, "/admin/areas", subdominio, new { nombre = "Secretaría", descripcion = "Atención" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var areaId = (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();

        var tramite = await escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", subdominio, new
        {
            nombre = "Constancia",
            descripcion = "Documento de prueba.",
            costo = "15.00",
            plazoDiasHabiles = 3,
            areaId,
            activo = false,
            requisitos = new[] { new { texto = "Partida de nacimiento", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Partida", condicion = "siempre" } },
            ruta = new[] { new { areaId, accion = "revisar_requisitos" } },
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);
        return (await EscenarioDeInvitaciones.JsonAsync(tramite)).GetProperty("tramite").GetProperty("id").GetGuid();
    }

    /// <summary>
    /// Crea en la institución del subdominio un administrador, un área, el horario de lunes a viernes de 8:00 a 17:00 y un trámite
    /// activo con dos requisitos de adjuntar: «Solicitud firmada» (siempre) y «Carta poder simple» (solo si el representante no es
    /// padre ni madre). Devuelve el trámite y la cookie del administrador.
    /// </summary>
    public static async Task<(Guid TramiteId, string CookieDelAdministrador)> SembrarTramiteActivoAsync(
        EscenarioDeInvitaciones escenario, string subdominio, Guid? institucion, string dni, string correo, string costo = "0.00")
    {
        var cuenta = await escenario.CrearCuentaAsync(dni, correo, conSegundoFactor: true, rolDePersonal: Roles.AdministradorDeInstitucion, institucion: institucion);
        var cookie = await escenario.SesionActivaAsync(cuenta);

        var area = await escenario.PedirAsync(HttpMethod.Post, "/admin/areas", subdominio, new { nombre = "Secretaría", descripcion = "Atención" }, cookie);
        Assert.Equal(HttpStatusCode.Created, area.StatusCode);
        var areaId = (await EscenarioDeInvitaciones.JsonAsync(area)).GetProperty("id").GetGuid();
        var tramos = Enumerable.Range(1, 5).Select(d => new { diaSemana = d, horaApertura = "08:00", horaCierre = "17:00" }).ToArray();
        var horario = await escenario.PedirAsync(HttpMethod.Put, "/admin/horario", subdominio, new { tramos }, cookie);
        Assert.Equal(HttpStatusCode.OK, horario.StatusCode);

        var tramite = await escenario.PedirAsync(HttpMethod.Post, "/admin/tramites", subdominio, new
        {
            nombre = "Constancia de estudios",
            descripcion = "Documento de prueba.",
            costo,
            plazoDiasHabiles = 3,
            areaId,
            activo = true,
            requisitos = new[]
            {
                new { texto = "Solicitud firmada", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Solicitud", condicion = "siempre" },
                new { texto = "Carta poder simple", obligatorio = true, modalidad = "adjuntar", nombreDocumento = "Carta poder", condicion = "representante_no_padre_madre" },
            },
            ruta = new[] { new { areaId, accion = "revisar_requisitos" } },
        }, cookie);
        Assert.Equal(HttpStatusCode.Created, tramite.StatusCode);
        return ((await EscenarioDeInvitaciones.JsonAsync(tramite)).GetProperty("tramite").GetProperty("id").GetGuid(), cookie);
    }

    /// <summary>Crea un administrado con casilla activa en la institución y devuelve su cuenta y la cookie de su sesión.</summary>
    public static async Task<(CuentaDePrueba Cuenta, string Cookie)> AdministradoConCasillaAsync(
        EscenarioDeInvitaciones escenario, Guid institucion, string dni, string correo)
    {
        var cuenta = await escenario.CrearCuentaAsync(dni, correo, institucion: institucion);
        await using (var ambito = escenario.Ambito(institucion))
        {
            var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
            db.Set<MesaPartes.Domain.Identidad.Casilla>().Add(MesaPartes.Domain.Identidad.Casilla.Activar(institucion, cuenta.Id, escenario.Reloj.AhoraUtc));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return (cuenta, await escenario.SesionActivaAsync(cuenta));
    }

    /// <summary>Solicitud con un contenido cualquiera (multipart) y los mismos encabezados que <c>PedirAsync</c>.</summary>
    public static async Task<HttpResponseMessage> PedirConContenidoAsync(
        EscenarioDeInvitaciones escenario, HttpMethod metodo, string ruta, string subdominio, HttpContent? contenido, string? cookie,
        IReadOnlyDictionary<string, string>? encabezados = null)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta) { Content = contenido };
        solicitud.Headers.Add("X-Forwarded-Host", $"{subdominio}.{EscenarioDeInvitaciones.Dominio}");
        solicitud.Headers.Add("X-Origin-Secret", EscenarioDeInvitaciones.Secreto);
        solicitud.Headers.Add("X-Requested-With", "mpv");
        if (cookie is not null)
        {
            solicitud.Headers.Add("Cookie", $"__Host-mpv_sesion={cookie}");
        }

        foreach (var (nombre, valor) in encabezados ?? new Dictionary<string, string>())
        {
            solicitud.Headers.Add(nombre, valor);
        }

        return await escenario.Cliente.SendAsync(solicitud, TestContext.Current.CancellationToken);
    }

    /// <summary><c>POST /presentaciones/borradores/{id}/adjuntos</c> con el archivo y el requisito en multipart.</summary>
    public static Task<HttpResponseMessage> SubirAsync(
        EscenarioDeInvitaciones escenario, string subdominio, string cookie, Guid borradorId, Guid requisitoId, byte[] contenido,
        string nombre = "solicitud.pdf", string tipoDeclarado = "application/pdf")
    {
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(tipoDeclarado);
        var formulario = new MultipartFormDataContent { { archivo, "archivo", nombre }, { new StringContent(requisitoId.ToString()), "requisitoId" } };
        return PedirConContenidoAsync(escenario, HttpMethod.Post, $"/presentaciones/borradores/{borradorId}/adjuntos", subdominio, formulario, cookie);
    }

    /// <summary><c>POST /presentaciones/borradores/{id}/enviar</c> con la declaración y la clave de solicitud.</summary>
    public static Task<HttpResponseMessage> EnviarAsync(
        EscenarioDeInvitaciones escenario, string subdominio, string cookie, Guid borradorId, Guid? clave, bool declaracion = true)
        => PedirConContenidoAsync(
            escenario, HttpMethod.Post, $"/presentaciones/borradores/{borradorId}/enviar", subdominio,
            System.Net.Http.Json.JsonContent.Create(new { declaracionDeVeracidad = declaracion }), cookie,
            clave is null ? null : new Dictionary<string, string> { ["Idempotency-Key"] = clave.Value.ToString() });

    /// <summary>
    /// Presenta un expediente en su propia transacción: toma el número del contador, guarda el expediente y su movimiento y
    /// confirma; con <paramref name="revertir"/> deshace todo al final, como una presentación que falla.
    /// </summary>
    public static async Task<NumeroDeExpediente> PresentarAsync(
        EscenarioDeInvitaciones escenario, Guid institucion, Guid tramiteId, Guid solicitante, Guid clave, DateTimeOffset ahora, bool revertir = false)
    {
        var cancelacion = TestContext.Current.CancellationToken;
        await using var ambito = escenario.Ambito(institucion);
        var db = ambito.ServiceProvider.GetRequiredService<MesaPartesDbContext>();
        var contador = ActivatorUtilities.CreateInstance<ContadorDeExpedientes>(ambito.ServiceProvider);
        var tramite = await db.Set<Tramite>().Include(t => t.Requisitos).Include(t => t.Ruta).AsNoTracking().SingleAsync(t => t.Id == tramiteId, cancelacion);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancelacion);
        var numero = await contador.SiguienteAsync(ahora, cancelacion);
        var presentado = Expediente.Presentar(
            institucion, numero, TramiteCongelado.Desde(tramite), solicitante, clave, ahora, HorarioDeAtencion.Crear([]).Valor, new HashSet<DateOnly>()).Valor;
        db.Add(presentado.Expediente);
        db.Add(presentado.Movimiento);
        await db.SaveChangesAsync(cancelacion);

        if (revertir)
        {
            await transaccion.RollbackAsync(cancelacion);
        }
        else
        {
            await transaccion.CommitAsync(cancelacion);
        }

        return numero;
    }
}
