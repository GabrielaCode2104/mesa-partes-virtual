using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Gestion;

/// <summary>
/// Quién ve el legajo de un expediente (enmienda 32, FR-308). Mesa de partes, en toda la institución. El resto del personal de
/// gestión, solo si tiene el expediente en su poder (su área es la actual o es la persona asignada), si ya pasó por él (su área
/// figura en un movimiento o él mismo actuó), si su área tiene un paso pendiente de la ruta o, para el director, si está para
/// aprobación y firma (esa bandeja es de toda la institución, FR-237). El administrador de la institución no es personal de
/// gestión y nunca llega aquí. Quien no cumple nada de esto no ve el legajo.
/// </summary>
public static class AccesoAlLegajo
{
    /// <summary>Agrupa los documentos del expediente por tipo; el resultado vigente es el último documento de respuesta.</summary>
    public static LegajoVista Agrupar(IReadOnlyList<Presentacion.AdjuntoVista> adjuntos)
    {
        ArgumentNullException.ThrowIfNull(adjuntos);
        return new LegajoVista(
            [.. adjuntos.Where(a => a.Rol is Domain.Documentos.RolDeAdjunto.Requisito or Domain.Documentos.RolDeAdjunto.Subsanacion)],
            [.. adjuntos.Where(a => a.Rol == Domain.Documentos.RolDeAdjunto.Interno).OrderBy(a => a.SubidoEn).ThenBy(a => a.Id)],
            adjuntos.Where(a => a.Rol == Domain.Documentos.RolDeAdjunto.Respuesta).MaxBy(a => (a.SubidoEn, a.Id)));
    }

    public static bool Puede(ActorDeGestion actor, Expediente expediente, IReadOnlyCollection<Movimiento> hojaDeRuta)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(expediente);
        ArgumentNullException.ThrowIfNull(hojaDeRuta);

        if (actor.Rol == Roles.MesaDePartes)
        {
            return true;
        }

        if (actor.Rol is not (Roles.ResponsableDeArea or Roles.Director))
        {
            return false;
        }

        if (expediente.PersonaAsignadaId == actor.Id || hojaDeRuta.Any(m => m.ActorId == actor.Id))
        {
            return true;
        }

        if (actor.Rol == Roles.Director && expediente.Estado == EstadoDeExpediente.ParaAprobacion)
        {
            return true;
        }

        if (actor.AreaId is not { } area)
        {
            return false;
        }

        return expediente.AreaActualId == area
            || hojaDeRuta.Any(m => m.AreaOrigenId == area || m.AreaDestinoId == area)
            || expediente.TramiteCongelado.Ruta.Any(p => p.AreaId == area && p.Orden >= expediente.PasoRutaActual);
    }
}
