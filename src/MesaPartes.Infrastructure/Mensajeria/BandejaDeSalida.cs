using System.Text.Json;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;

namespace MesaPartes.Infrastructure.Mensajeria;

/// <summary>
/// Bandeja de salida sobre el <see cref="MesaPartesDbContext"/> de la solicitud (T052, R-08, FR-035). El mensaje se agrega
/// a la unidad de trabajo: se guarda en la misma transacción que el cambio de negocio. El destinatario y los parámetros se
/// cifran al guardar (T043). <see cref="PublicarPendientes"/> se llama después de confirmar y encola un trabajo por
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

    public void PublicarPendientes()
    {
        foreach (var (mensajeId, institucionId) in _pendientes)
        {
            publicador.Publicar(mensajeId, institucionId);
        }

        _pendientes.Clear();
    }
}
