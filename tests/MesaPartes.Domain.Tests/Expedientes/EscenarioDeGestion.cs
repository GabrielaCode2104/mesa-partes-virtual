using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Expedientes;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Domain.Tests.Expedientes;

/// <summary>
/// Datos comunes de las pruebas de gestión (T279): horario de lunes a viernes de 8:00 a 17:00 en Lima, septiembre de 2026 (sin
/// feriados nacionales) y un trámite gratuito de 10 días hábiles con la ruta mesa de partes, Secretaría, Dirección y Secretaría.
/// Presentado el martes 01/09/2026 a las 10:00, vence el martes 15/09/2026 a las 17:00.
/// </summary>
internal static class EscenarioDeGestion
{
    public static readonly Guid Institucion = Guid.NewGuid();
    public static readonly Guid MesaDePartes = Guid.NewGuid();
    public static readonly Guid Secretaria = Guid.NewGuid();
    public static readonly Guid Direccion = Guid.NewGuid();
    public static readonly Guid Tesoreria = Guid.NewGuid();

    public static readonly HorarioDeAtencion Horario = HorarioDeAtencion.Crear(
        [.. Enumerable.Range(1, 5).Select(d => new TramoDeAtencion(d, new TimeOnly(8, 0), new TimeOnly(17, 0)))]).Valor;

    public static readonly IReadOnlySet<DateOnly> SinInhabiles = new HashSet<DateOnly>();

    /// <summary>Instante en UTC de una hora de pared de Lima (UTC-5) de septiembre de 2026.</summary>
    public static DateTimeOffset Lima(int dia, int hora, int minuto = 0) => new(2026, 9, dia, hora + 5, minuto, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Presentado = Lima(1, 10);

    private static NuevoRequisito[] Requisitos() =>
    [
        new NuevoRequisito("Solicitud dirigida al director", true, ModalidadDeRequisito.Adjuntar, "Solicitud", CondicionDeRequisito.Siempre),
        new NuevoRequisito("Carta poder simple", true, ModalidadDeRequisito.Adjuntar, "Carta poder", CondicionDeRequisito.RepresentanteNoPadreMadre),
    ];

    /// <summary>
    /// T517 (FR-328): una ruta cuyo primer paso no es el de mesa de partes: Secretaría con visto bueno, Dirección que aprueba y firma, y
    /// mesa de partes que notifica. El expediente nace con Secretaría como área actual y el primer paso en curso.
    /// </summary>
    public static TramiteCongelado TramiteQueEmpiezaEnSecretaria() => TramiteCongelado.Desde(Domain.Tramites.Tramite.Crear(
        Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, Secretaria, Requisitos(),
        [
            new NuevoPaso(Secretaria, AccionDePaso.RevisarVistoBueno),
            new NuevoPaso(Direccion, AccionDePaso.AprobarFirmar),
            new NuevoPaso(MesaDePartes, AccionDePaso.Notificar),
        ]).Valor);

    public static TramiteCongelado Tramite() => TramiteCongelado.Desde(Domain.Tramites.Tramite.Crear(
        Institucion, "Constancia de estudios", "Constancia.", Dinero.Crear(0m).Valor, 10, MesaDePartes,
        Requisitos(),
        [
            new NuevoPaso(MesaDePartes, AccionDePaso.RevisarRequisitos),
            // T491: «Enviar a aprobación» solo existe en el área del paso «Aprobar y firmar»; en este escenario es la de quien atiende.
            new NuevoPaso(Secretaria, AccionDePaso.AprobarFirmar),
            new NuevoPaso(Direccion, AccionDePaso.RevisarVistoBueno),
            new NuevoPaso(Secretaria, AccionDePaso.Notificar),
        ]).Valor);

    public static Expediente Presentar(TramiteCongelado? tramite = null)
        => Expediente.Presentar(Institucion, NumeroDeExpediente.Crear(2026, 1), tramite ?? Tramite(), Guid.NewGuid(), Guid.NewGuid(),
            Presentado, Horario, SinInhabiles).Valor.Expediente;

    public static ActorDeGestion Mesa() => new(Guid.NewGuid(), Roles.MesaDePartes, MesaDePartes, "idx-mesa");

    public static ActorDeGestion ResponsableDe(Guid area) => new(Guid.NewGuid(), Roles.ResponsableDeArea, area, "idx-responsable");

    public static ActorDeGestion Director() => new(Guid.NewGuid(), Roles.Director, Direccion, "idx-director");

    /// <summary>Clave de verificación del requisito en la posición indicada del trámite congelado.</summary>
    public static string Clave(Expediente expediente, int indice) => expediente.TramiteCongelado.Requisitos[indice].Id.ToString();

    /// <summary>Verificación con todas las filas conformes para un trámite para sí mismo (solo la solicitud).</summary>
    public static VerificacionDeRequisitos TodoConforme(Expediente expediente)
        => VerificacionDeRequisitos.Crear(expediente.TramiteCongelado, RelacionConElBeneficiario.Propio,
            [new FilaDeVerificacion(Clave(expediente, 0), true)]).Valor;

    /// <summary>Lleva el expediente a <c>derivado</c> en Secretaría (el paso sugerido) y devuelve la hoja de ruta escrita.</summary>
    public static List<Movimiento> DerivarASecretaria(Expediente expediente, DateTimeOffset? cuando = null)
    {
        var cambio = expediente.VerificarYDerivar(Mesa(), TodoConforme(expediente), null, null, null, null, 2, cuando ?? Lima(2, 9)).Valor;
        return [.. cambio.Movimientos];
    }
}
