using System.Text.Json;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>
/// Bandeja de salida sobre el <see cref="MesaPartesDbContext"/> de la solicitud (T052, R-08, FR-035). El mensaje se agrega
/// a la unidad de trabajo: se guarda en la misma transacción que el cambio de negocio. El destinatario y los parámetros se
/// cifran al guardar (T043). <see cref="PublicarPendientesAsync"/> se llama después de confirmar y encola un trabajo por
/// mensaje con solo sus identificadores.
/// </summary>
public sealed class BandejaDeSalida(
    MesaPartesDbContext db, IContextoDeInstitucion contexto, IReloj reloj, IPublicadorDeEnvios publicador) : IBandejaDeSalida
{
    private readonly List<(Guid MensajeId, Guid? InstitucionId)> _pendientes = [];

    public Guid Encolar(
        CanalDeMensaje canal, string plantilla, string destinatario, IReadOnlyDictionary<string, string> parametros)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatario);
        PlantillasDeMensajes.Validar(plantilla, parametros);

        var institucion = contexto.EsPlataforma ? (Guid?)null : contexto.InstitucionId;
        var mensaje = new MensajeSaliente
        {
            Id = Guid.CreateVersion7(), // el cifrado necesita el identificador de la fila antes de guardar
            InstitucionId = institucion,
            Canal = canal == CanalDeMensaje.Correo ? MensajeSaliente.CanalCorreo : MensajeSaliente.CanalSms,
            Plantilla = plantilla,
            DestinatarioEnClaro = destinatario,
            ParametrosEnClaro = JsonSerializer.Serialize(parametros),
            CreadoEn = reloj.AhoraUtc,
        };
        db.Add(mensaje);
        _pendientes.Add((mensaje.Id, institucion));
        return mensaje.Id;
    }

    public async Task PublicarPendientesAsync(CancellationToken cancelacion = default)
    {
        if (_pendientes.Count == 0)
        {
            return;
        }

        // Primero se publica y después se marca: si el proceso muere en medio, el mensaje queda sin marca y el barrido lo
        // vuelve a publicar (el envío es idempotente). Al revés, un mensaje marcado sin trabajo no se recuperaría nunca.
        foreach (var (mensajeId, institucionId) in _pendientes)
        {
            publicador.Publicar(mensajeId, institucionId);
        }

        var ids = _pendientes.Select(p => p.MensajeId).ToList();
        var ahora = reloj.AhoraUtc;
        await db.Set<MensajeSaliente>()
            .Where(m => ids.Contains(m.Id))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.PublicadoEn, ahora), cancelacion);
        _pendientes.Clear();
    }
}
