using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Tramites;

namespace MesaPartes.Application.Tramites;

/// <summary>Un requisito tal como lo entrega la API (esquemas <c>RequisitoPublico</c> y requisito de <c>TramiteAdmin</c>).</summary>
public sealed record RequisitoVista(Guid Id, string Texto, bool Obligatorio, string Modalidad, string? NombreDocumento, string Condicion);

/// <summary>Un paso de la ruta sugerida, con el nombre del área para mostrarlo.</summary>
public sealed record PasoVista(Guid AreaId, string AreaNombre, string Accion);

/// <summary>Trámite para el público (sin sesión): solo activos y sin la ruta interna (FR-205).</summary>
public sealed record TramitePublicoVista(
    Guid Id, string Nombre, string Descripcion, string Costo, int PlazoDiasHabiles, string Area, IReadOnlyList<RequisitoVista> Requisitos);

/// <summary>Catálogo público con su rótulo según el tipo de institución: «TUPA» o «Tarifario» (FR-274).</summary>
public sealed record CatalogoPublico(string Rotulo, IReadOnlyList<TramitePublicoVista> Tramites);

/// <summary>Trámite para el administrador de la institución, con la ruta y la versión.</summary>
public sealed record TramiteAdminVista(
    Guid Id, string Nombre, string Descripcion, string Costo, int PlazoDiasHabiles, Guid AreaId, string AreaNombre, bool Activo, int Version,
    IReadOnlyList<RequisitoVista> Requisitos, IReadOnlyList<PasoVista> Ruta);

/// <summary>Resultado de guardar un trámite: la vista y las advertencias que no bloquean (FR-271).</summary>
public sealed record TramiteGuardado(TramiteAdminVista Tramite, IReadOnlyList<AdvertenciaDeRequisito> Advertencias);

/// <summary>
/// Datos de un trámite (esquema <c>TramiteEntrada</c>). El costo viaja como texto con dos decimales. <c>Activo</c> solo se usa al
/// crear: para activar o desactivar un trámite que ya existe están sus propias operaciones.
/// </summary>
public sealed record EntradaDeTramite(
    string? Nombre, string? Descripcion, string Costo, int PlazoDiasHabiles, Guid AreaId,
    IReadOnlyList<NuevoRequisito> Requisitos, IReadOnlyList<NuevoPaso> Ruta, bool Activo);

/// <summary>Configuración de trámites de la institución (<c>configuracion_tramites</c>, PA-01, FR-256).</summary>
public sealed record ConfiguracionDeTramites(int PlazoSubsanacionDias, int UmbralPorVencerDias)
{
    public const int PlazoDeSubsanacionMinimo = 1;
    public const int PlazoDeSubsanacionMaximo = 10;
    public const int UmbralMaximo = 10;

    /// <summary>Valores que valen mientras la institución no guarde su propia fila.</summary>
    public static ConfiguracionDeTramites PorDefecto { get; } = new(2, 0);
}

/// <summary>Resultado de cargar el TUPA de ejemplo (FR-206).</summary>
public sealed record ResultadoDeSemilla(int TramitesCreados, bool HorarioDeDemostracionCreado);

/// <summary>Rótulo del catálogo según el tipo de institución (FR-274, R-220).</summary>
public static class RotuloDelCatalogo
{
    public const string Publica = "TUPA";
    public const string Privada = "Tarifario";

    public static string Para(string? tipoDeInstitucion) => tipoDeInstitucion == Domain.Instituciones.Institucion.TipoPrivada ? Privada : Publica;
}

/// <summary>
/// Casos de uso del catálogo de trámites de la institución del contexto (FR-201 a FR-206, FR-260, FR-271, FR-274). Todo es de la
/// institución de la sesión: un trámite de otra institución es <c>no_encontrado</c>.
/// </summary>
public interface ITramites
{
    /// <summary>Trámites activos con el rótulo del catálogo; no necesita sesión.</summary>
    Task<CatalogoPublico> CatalogoPublicoAsync(CancellationToken cancelacion);

    /// <summary>Un trámite activo; uno inactivo o ajeno es <c>no_encontrado</c>.</summary>
    Task<Resultado<TramitePublicoVista>> ObtenerPublicoAsync(Guid id, CancellationToken cancelacion);

    Task<IReadOnlyList<TramiteAdminVista>> ListarAdminAsync(CancellationToken cancelacion);

    Task<Resultado<TramiteAdminVista>> ObtenerAdminAsync(Guid id, CancellationToken cancelacion);

    /// <summary>
    /// Crea un trámite (inactivo, o activo si <c>Activo</c> y la institución tiene horario). Errores: reglas del dominio,
    /// <c>area_invalida</c>, <c>tramite_duplicado</c> y <c>horario_requerido</c>.
    /// </summary>
    Task<Resultado<TramiteGuardado>> CrearAsync(Guid actorId, EntradaDeTramite entrada, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Edita sin cambiar el estado activo; solo rige para expedientes nuevos (FR-253).</summary>
    Task<Resultado<TramiteGuardado>> EditarAsync(
        Guid actorId, Guid id, EntradaDeTramite entrada, string? direccionIp, CancellationToken cancelacion);

    /// <summary>Error <c>horario_requerido</c> si la institución no tiene horario (FR-260).</summary>
    Task<Resultado<TramiteAdminVista>> ActivarAsync(Guid actorId, Guid id, string? direccionIp, CancellationToken cancelacion);

    Task<Resultado<TramiteAdminVista>> DesactivarAsync(Guid actorId, Guid id, string? direccionIp, CancellationToken cancelacion);

    Task<ConfiguracionDeTramites> ObtenerConfiguracionAsync(CancellationToken cancelacion);

    /// <summary>Error <c>validacion</c> si el plazo de subsanación no está entre 1 y 10 o el umbral no está entre 0 y 10.</summary>
    Task<Resultado<ConfiguracionDeTramites>> ActualizarConfiguracionAsync(
        Guid actorId, ConfiguracionDeTramites configuracion, string? direccionIp, CancellationToken cancelacion);
}
