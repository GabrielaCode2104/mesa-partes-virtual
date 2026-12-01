using MesaPartes.Application.Instituciones;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Application.Puertos;

/// <summary>
/// Almacén de instituciones (T079, Infrastructure, PostgreSQL). Las instituciones son datos de plataforma: se leen y escriben en el
/// contexto «plataforma» (y la propia fila en el de «institución»), con las políticas RLS de T080. Los cambios quedan en la unidad de
/// trabajo de la solicitud junto con el evento de auditoría y se confirman con <see cref="GuardarAsync"/>.
/// </summary>
public interface IRepositorioDeInstituciones
{
    /// <summary>La institución con seguimiento de cambios, o nulo si no existe o no es visible en el contexto actual.</summary>
    Task<Institucion?> ObtenerAsync(Guid id, CancellationToken cancelacion);

    /// <summary>Indica si ya hay una institución con el subdominio (en minúsculas).</summary>
    Task<bool> ExisteSubdominioAsync(string subdominio, CancellationToken cancelacion);

    /// <summary>Agrega la institución a la unidad de trabajo; no la guarda todavía.</summary>
    void Agregar(Institucion institucion);

    /// <summary>
    /// Confirma los cambios y los eventos de auditoría pendientes en una sola transacción. Devuelve falso, sin guardar nada, si el
    /// subdominio ya existe (violación de la unicidad por una carrera entre dos registros).
    /// </summary>
    Task<bool> GuardarAsync(CancellationToken cancelacion);

    /// <summary>
    /// Instituciones ordenadas en la base de datos por columnas no cifradas (nombre y subdominio). Con <paramref name="termino"/>
    /// filtra por texto en el nombre o el subdominio sin distinguir mayúsculas y tomando los comodines como texto.
    /// </summary>
    Task<IReadOnlyList<Institucion>> ListarAsync(string? termino, int pagina, int tamano, CancellationToken cancelacion);

    /// <summary>Cantidad de superadministradores activos (FR-044).</summary>
    Task<int> ContarSuperadministradoresActivosAsync(CancellationToken cancelacion);

    /// <summary>
    /// Identificadores de las instituciones cuya invitación de administrador ya fue activada (T149, P064): el mismo criterio con el que
    /// el reenvío responde <c>institucion_con_administrador</c>. Solo identificadores, ningún dato de la persona (FR-026): el contexto
    /// de plataforma no lee <c>invitaciones</c>, así que la lectura usa una función <c>SECURITY DEFINER</c>.
    /// </summary>
    Task<IReadOnlySet<Guid>> IdsConAdministradorAsync(CancellationToken cancelacion);
}

/// <summary>
/// Invita al primer administrador de una institución recién registrada (T079, T080, FR-001, FR-026). Cifra sus nombres y su correo
/// con la clave de la institución, deja la invitación con la función <c>invitar_primer_administrador</c> (la única vía del contexto
/// de plataforma hacia <c>invitaciones</c>) y encola el correo con el enlace de activación. El superadministrador nunca conoce el
/// DNI ni el celular: los completa la persona al activar. La institución debe estar ya confirmada en la base de datos, porque las
/// claves de cifrado se crean con otra conexión y con clave foránea hacia ella. Sirve también para reenviar (T143): invalida las
/// invitaciones anteriores de administrador sin usar y falla con <c>institucion_con_administrador</c> (409) si la institución ya
/// tiene un administrador.
/// </summary>
public interface IInvitadorDelPrimerAdministrador
{
    Task<Resultado> InvitarAsync(
        Guid institucionId, string subdominio, string nombreDeInstitucion, NuevoAdministrador administrador, Guid creadaPor,
        CancellationToken cancelacion);
}

/// <summary>
/// Revoca todas las sesiones de una institución (FR-005, SC-008). Se hace con el contexto de esa institución fijado, porque desde el
/// contexto de plataforma las sesiones de una institución no son visibles por RLS.
/// </summary>
public interface IRevocadorDeSesionesDeInstitucion
{
    /// <summary>Devuelve cuántas sesiones cerró.</summary>
    Task<int> RevocarAsync(Guid institucionId, string motivo, CancellationToken cancelacion);
}
