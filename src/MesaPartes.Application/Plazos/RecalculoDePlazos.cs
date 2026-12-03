using System.Globalization;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Plazos;

/// <summary>Expedientes de la institución del contexto con plazo en curso (T361, FR-276).</summary>
public interface IRepositorioDeRecalculoDePlazos
{
    /// <summary>Expedientes con plazo corriendo (en revisión, derivados, en atención o para aprobación), con seguimiento de cambios.</summary>
    Task<IReadOnlyList<Expediente>> ExpedientesConPlazoEnCursoAsync(CancellationToken cancelacion);

    Task GuardarCambiosAsync(CancellationToken cancelacion);
}

/// <summary>
/// Recálculo único e idempotente de los plazos guardados de la institución del contexto (T361, FR-276, R-223). Recalcula cada
/// expediente con plazo en curso con el calendario vigente; solo cambia y audita (<c>plazo.recalculado</c>, a nombre del
/// sistema, con la fecha anterior y la nueva) los que difieren, y guarda una sola vez. Una institución sin horario no cambia
/// nada: la calculadora no puede contar días hábiles y el vencimiento guardado se mantiene.
/// </summary>
public sealed class RecalculoDePlazos(IRepositorioDeRecalculoDePlazos repositorio, ICalendarioInstitucional calendario, IRegistroDeAuditoria auditoria)
{
    /// <summary>Recalcula y devuelve cuántos expedientes cambiaron.</summary>
    public async Task<int> RecalcularAsync(CancellationToken cancelacion)
    {
        var expedientes = await repositorio.ExpedientesConPlazoEnCursoAsync(cancelacion);
        if (expedientes.Count == 0)
        {
            return 0;
        }

        var vigente = await calendario.ObtenerAsync(cancelacion);
        var cambiados = 0;
        foreach (var expediente in expedientes)
        {
            var recalculado = expediente.RecalcularPlazo(vigente.Horario, vigente.DiasInhabiles);
            if (recalculado.EsFallo || recalculado.Valor is not { } cambio)
            {
                continue;
            }

            cambiados++;
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PlazoRecalculado, ResultadoDeAuditoria.Exito)
            {
                ActorRol = Expediente.RolDelSistema,
                EntidadTipo = "expediente",
                EntidadId = expediente.Id,
                Motivo = $"Vencía el {Fecha(cambio.Anterior)}; ahora vence el {Fecha(cambio.Nuevo)}.",
            });
        }

        if (cambiados > 0)
        {
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return cambiados;
    }

    private static string Fecha(DateTimeOffset instante)
        => CalendarioDeLima.HoraDeLima(instante).ToString("dd/MM/yyyy H:mm", CultureInfo.InvariantCulture);
}
