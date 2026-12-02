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
