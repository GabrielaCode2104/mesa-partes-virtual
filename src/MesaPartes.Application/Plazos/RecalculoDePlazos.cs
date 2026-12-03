using System.Globalization;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;

namespace MesaPartes.Application.Plazos;

/// <summary>Expedientes de la institución del contexto con plazo en curso (T361, FR-276).</summary>
public interface IRepositorioDeRecalculoDePlazos
{
    /// <summary>Si la institución del contexto ya tiene el registro de la tarea con esa clave (T386).</summary>
    Task<bool> YaEjecutadaAsync(string clave, CancellationToken cancelacion);

    /// <summary>Agrega el registro de la tarea; se guarda con el resto de la unidad de trabajo (T386).</summary>
    void Agregar(EjecucionUnica ejecucion);

    /// <summary>Expedientes con plazo corriendo (en revisión, derivados, en atención o para aprobación), con seguimiento de cambios.</summary>
    Task<IReadOnlyList<Expediente>> ExpedientesConPlazoEnCursoAsync(CancellationToken cancelacion);

    Task GuardarCambiosAsync(CancellationToken cancelacion);
}

/// <summary>
/// Recálculo de los plazos guardados de la institución del contexto, una sola vez por institución (T361, T386, FR-276, R-223,
/// R-226). Si ya existe el registro de <see cref="Clave"/>, no hace nada. Si no, recalcula cada expediente con plazo en curso con
/// el calendario vigente, cambia y audita (<c>plazo.recalculado</c>, a nombre del sistema, con la fecha anterior y la nueva) solo
/// los que difieren, y escribe el registro en el mismo guardado. Si algún vencimiento no se pudo calcular (por ejemplo, sin
/// horario), guarda lo que cambió pero no deja el registro, para reintentar en el siguiente arranque.
/// </summary>
public sealed class RecalculoDePlazos(
    IRepositorioDeRecalculoDePlazos repositorio,
    ICalendarioInstitucional calendario,
    IRegistroDeAuditoria auditoria,
    IContextoDeInstitucion contexto,
    IReloj reloj)
{
    /// <summary>Clave del recálculo por la regla de días hábiles y feriados de R-223 (T386). Una regla nueva trae una clave nueva.</summary>
    public const string Clave = "plazos.dias_habiles_r223";

    /// <summary>Recalcula y devuelve cuántos expedientes cambiaron (cero si la tarea ya había corrido).</summary>
    public async Task<int> RecalcularAsync(CancellationToken cancelacion)
    {
        if (await repositorio.YaEjecutadaAsync(Clave, cancelacion))
        {
            return 0;
        }

        var expedientes = await repositorio.ExpedientesConPlazoEnCursoAsync(cancelacion);
        var vigente = await calendario.ObtenerAsync(cancelacion);
        var cambiados = 0;
        var fallidos = 0;
        foreach (var expediente in expedientes)
        {
            var recalculado = expediente.RecalcularPlazo(vigente.Horario, vigente.DiasInhabiles);
            if (recalculado.EsFallo)
            {
                fallidos++;
                continue;
            }

            if (recalculado.Valor is not { } cambio)
            {
                continue;
            }

            cambiados++;
            auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.PlazoRecalculado, ResultadoDeAuditoria.Exito)
            {
                ActorRol = Expediente.RolDelSistema,
                EntidadTipo = "expediente",
                EntidadId = expediente.Id,
                Motivo = $"Vencía el {Fecha(cambio.Anterior)}. Ahora vence el {Fecha(cambio.Nuevo)}.",
            });
        }

        if (fallidos == 0)
        {
            repositorio.Agregar(EjecucionUnica.Registrar(contexto.InstitucionId, Clave, reloj.AhoraUtc, cambiados));
        }

        if (cambiados > 0 || fallidos == 0)
        {
            await repositorio.GuardarCambiosAsync(cancelacion);
        }

        return cambiados;
    }

    private static string Fecha(DateTimeOffset instante)
        => CalendarioDeLima.HoraDeLima(instante).ToString("dd/MM/yyyy H:mm", CultureInfo.InvariantCulture);
}
