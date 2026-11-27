using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Instituciones;

/// <summary>
/// Casos de uso de plataforma sobre las instituciones (T079, FR-001, FR-003, FR-004, FR-005, FR-036). Orquesta el dominio
/// (<see cref="Institucion"/>) con los puertos: repositorio, invitación del primer administrador, almacén de logotipos, revocación
/// de sesiones, caché, auditoría y bandeja de salida. No toca EF Core ni HTTP.
/// </summary>
public sealed class ServicioDeInstituciones(
    IRepositorioDeInstituciones repositorio,
    IInvitadorDelPrimerAdministrador invitador,
    IRevocadorDeSesionesDeInstitucion revocador,
    IAlmacenDeLogotipos almacen,
    ICacheDeInstitucion cache,
    IRegistroDeAuditoria auditoria,
    IBandejaDeSalida bandeja,
    IContextoDeInstitucion contexto,
    IReloj reloj) : IInstituciones
{
    /// <summary>Instituciones por página de la búsqueda.</summary>
    public const int TamanoDePagina = 25;

    public const string CodigoNoEncontrada = "institucion_no_encontrada";

    private const int LongitudMinimaDelTermino = 2;
    private const int LongitudMaximaDelTermino = 100;
    private const int LongitudMinimaDeNombres = 2;
    private const int LongitudMaximaDeNombres = 150;

    private static ErrorDeDominio NoEncontrada
        => ErrorDeDominio.NoEncontrado(CodigoNoEncontrada, "Institución no encontrada.");

    // ---------- registro ----------

    public async Task<Resultado<InstitucionDePlataforma>> RegistrarAsync(
        RegistroDeInstitucion registro, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(registro);
        ArgumentNullException.ThrowIfNull(actor);

        var creada = Institucion.Registrar(
            Identificadores.Nuevo(reloj), registro.Nombre, registro.Tipo, registro.Subdominio, registro.ColorInstitucional, reloj.AhoraUtc);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(creada.Error!);
        }

        var administrador = ValidarAdministrador(registro.PrimerAdministrador);
        if (administrador.EsFallo)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(administrador.Error!);
        }

        var institucion = creada.Valor;
        if (await repositorio.ExisteSubdominioAsync(institucion.Subdominio, cancelacion))
        {
            return Resultado.Fallo<InstitucionDePlataforma>(SubdominioEnUso);
        }

        repositorio.Agregar(institucion);
        Auditar(CatalogoDeAcciones.InstitucionRegistrada, institucion.Id, actor, motivo: null);
        if (!await repositorio.GuardarAsync(cancelacion))
        {
            return Resultado.Fallo<InstitucionDePlataforma>(SubdominioEnUso);
        }

        // La institución ya está confirmada: ahora se puede cifrar con su clave y dejar la invitación. Si esto falla (por una excepción
        // o por un error devuelto) la institución NO se borra: sus claves de cifrado pueden existir ya y el borrado no es confiable.
        // Queda registrada y auditada, sin administrador, y el superadministrador recupera el registro con el reenvío de la
        // invitación (T143).
        var invitacion = await invitador.InvitarAsync(
            institucion.Id, institucion.Subdominio, institucion.Nombre, administrador.Valor, actor.UsuarioId, cancelacion);
        if (invitacion.EsFallo)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(invitacion.Error!);
        }

        await InvalidarCachesAsync(institucion, cancelacion);
        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito(await ADtoConsultandoAsync(institucion, cancelacion));
    }

    public async Task<Resultado> ReenviarInvitacionDelAdministradorAsync(
        Guid id, NuevoAdministrador administrador, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        if (institucion is null)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        if (institucion.Estado != Institucion.EstadoActiva)
        {
            // El enlace de una institución desactivada respondería 403: no tiene sentido enviarlo.
            return Resultado.Fallo(ErrorDeDominio.Conflicto("institucion_no_disponible", "La institución está desactivada."));
        }

        var validado = ValidarAdministrador(administrador);
        if (validado.EsFallo)
        {
            return Resultado.Fallo(validado.Error!);
        }

        // El evento se guarda en la misma transacción que la invitación; si la invitación falla, no se guarda ninguno.
        Auditar(CatalogoDeAcciones.InstitucionEditada, institucion.Id, actor, motivo: "reenvio_invitacion_administrador");
        var invitacion = await invitador.InvitarAsync(
            institucion.Id, institucion.Subdominio, institucion.Nombre, validado.Valor, actor.UsuarioId, cancelacion);
        if (invitacion.EsFallo)
        {
            return invitacion;
        }

        await PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito();
    }

    // ---------- edición ----------

    public async Task<Resultado<InstitucionDePlataforma>> EditarAsync(
        Guid id, EdicionDeInstitucion edicion, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(edicion);
        ArgumentNullException.ThrowIfNull(actor);

        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        if (institucion is null)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(NoEncontrada);
        }

        var editada = institucion.Editar(edicion.Nombre, edicion.Tipo, edicion.ColorInstitucional, reloj.AhoraUtc);
        if (editada.EsFallo)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(editada.Error!);
        }

        Auditar(CatalogoDeAcciones.InstitucionEditada, institucion.Id, actor, motivo: null);
        await repositorio.GuardarAsync(cancelacion);
        await InvalidarCachesAsync(institucion, cancelacion);
        return Resultado.Exito(await ADtoConsultandoAsync(institucion, cancelacion));
    }

    public async Task<Resultado<InstitucionDePlataforma>> ReemplazarLogotipoAsync(
        Guid id, ReadOnlyMemory<byte> contenido, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        if (institucion is null)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(NoEncontrada);
        }

        var guardado = await almacen.GuardarAsync(institucion.Id, contenido, cancelacion);
        if (guardado.EsFallo)
        {
            return Resultado.Fallo<InstitucionDePlataforma>(guardado.Error!);
        }

        var anterior = institucion.LogotipoClave;
        institucion.AsignarLogotipo(guardado.Valor.Clave, reloj.AhoraUtc);
        Auditar(CatalogoDeAcciones.InstitucionEditada, institucion.Id, actor, motivo: "logotipo");
        await repositorio.GuardarAsync(cancelacion);

        // El logotipo anterior se borra a las 24 horas, salvo que sea el mismo contenido (la misma clave por hash).
        if (anterior is not null && !string.Equals(anterior, guardado.Valor.Clave, StringComparison.Ordinal))
        {
            almacen.ProgramarEliminacion(anterior, ClavesDeLogotipo.EsperaDeLaLimpieza);
        }

        await InvalidarCachesAsync(institucion, cancelacion);
        return Resultado.Exito(await ADtoConsultandoAsync(institucion, cancelacion));
    }

    // ---------- estado ----------

    public async Task<Resultado> DesactivarAsync(Guid id, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        if (institucion is null)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        var desactivada = institucion.Desactivar(reloj.AhoraUtc);
        if (desactivada.EsFallo)
        {
            return desactivada;
        }

        Auditar(CatalogoDeAcciones.InstitucionDesactivada, institucion.Id, actor, motivo: null);
        await repositorio.GuardarAsync(cancelacion);
        await InvalidarCachesAsync(institucion, cancelacion);
        // El acceso queda cerrado de inmediato: ninguna sesión abierta sobrevive, ni siquiera tras reactivar.
        await revocador.RevocarAsync(institucion.Id, "institucion_desactivada", cancelacion);
        return Resultado.Exito();
    }

    public async Task<Resultado> ReactivarAsync(Guid id, ActorDePlataforma actor, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);

        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        if (institucion is null)
        {
            return Resultado.Fallo(NoEncontrada);
        }

        var reactivada = institucion.Reactivar(reloj.AhoraUtc);
        if (reactivada.EsFallo)
        {
            return reactivada;
        }

        Auditar(CatalogoDeAcciones.InstitucionReactivada, institucion.Id, actor, motivo: null);
        await repositorio.GuardarAsync(cancelacion);
        await InvalidarCachesAsync(institucion, cancelacion);
        return Resultado.Exito();
    }

    // ---------- consultas ----------

    public async Task<DisponibilidadDeSubdominio> ComprobarSubdominioAsync(string? valor, CancellationToken cancelacion)
    {
        var validado = Subdominio.Validar(valor);
        if (validado.EsFallo)
        {
            return new DisponibilidadDeSubdominio(
                false, validado.Error!.Codigo == Subdominio.CodigoReservado ? "reservado" : "formato_invalido");
        }

        return await repositorio.ExisteSubdominioAsync(validado.Valor, cancelacion)
            ? new DisponibilidadDeSubdominio(false, "en_uso")
            : new DisponibilidadDeSubdominio(true, null);
    }

    public async Task<ListaDeInstituciones> ListarAsync(CancellationToken cancelacion)
        => await ArmarListaAsync(termino: null, pagina: 1, tamano: int.MaxValue, cancelacion);

    public async Task<Resultado<ListaDeInstituciones>> BuscarAsync(string? termino, int pagina, CancellationToken cancelacion)
    {
        var recortado = termino?.Trim() ?? string.Empty;
        if (recortado.Length is < LongitudMinimaDelTermino or > LongitudMaximaDelTermino || pagina < 1)
        {
            return Resultado.Fallo<ListaDeInstituciones>(
                ErrorDeDominio.Validacion("validacion", "El término debe tener de 2 a 100 caracteres y la página debe ser 1 o mayor."));
        }

        return Resultado.Exito(await ArmarListaAsync(recortado, pagina, TamanoDePagina, cancelacion));
    }

    public async Task<Resultado<InstitucionDePlataforma>> ObtenerAsync(Guid id, CancellationToken cancelacion)
    {
        var institucion = await repositorio.ObtenerAsync(id, cancelacion);
        return institucion is null
            ? Resultado.Fallo<InstitucionDePlataforma>(NoEncontrada)
            : Resultado.Exito(await ADtoConsultandoAsync(institucion, cancelacion));
    }

    public async Task<Resultado<IdentidadPublica>> ObtenerIdentidadActualAsync(CancellationToken cancelacion)
    {
        // El acceso de plataforma (subdominio admin) no es una institución: no tiene identidad pública.
        if (!contexto.EstaFijado || contexto.EsPlataforma)
        {
            return Resultado.Fallo<IdentidadPublica>(NoEncontrada);
        }

        var institucionId = contexto.InstitucionId;
        try
        {
            var identidad = await cache.ObtenerOCrearAsync(
                institucionId,
                ClavesDeCache.Identidad(institucionId),
                async ct =>
                {
                    var institucion = await repositorio.ObtenerAsync(institucionId, ct) ?? throw new InstitucionInexistenteException();
                    return new IdentidadPublica(
                        institucion.Nombre, institucion.Tipo, institucion.Subdominio, UrlDelLogotipo(institucion), institucion.ColorInstitucional);
                },
                ClavesDeCache.VigenciaDeIdentidad,
                [ClavesDeCache.EtiquetaDeInstitucion(institucionId)],
                cancelacion: cancelacion);
            return Resultado.Exito(identidad);
        }
        catch (InstitucionInexistenteException)
        {
            return Resultado.Fallo<IdentidadPublica>(NoEncontrada);
        }
    }

    // ---------- apoyo ----------

    private static ErrorDeDominio SubdominioEnUso
        => ErrorDeDominio.Conflicto("subdominio_en_uso", "El subdominio ya está en uso.");

    private static Resultado<NuevoAdministrador> ValidarAdministrador(NuevoAdministrador? administrador)
    {
        var nombres = administrador?.Nombres?.Trim() ?? string.Empty;
        var correo = administrador?.Correo?.Trim() ?? string.Empty;
        return nombres.Length is >= LongitudMinimaDeNombres and <= LongitudMaximaDeNombres && ReglasDeInvitaciones.EsCorreoValido(correo)
            ? Resultado.Exito(new NuevoAdministrador(nombres, correo))
            : Resultado.Fallo<NuevoAdministrador>(
                ErrorDeDominio.Validacion("validacion", "Indique los nombres y un correo válido del primer administrador."));
    }

    private void Auditar(string accion, Guid institucionId, ActorDePlataforma actor, string? motivo)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actor.UsuarioId,
            ActorRol = Roles.Superadministrador,
            EntidadTipo = "institucion",
            EntidadId = institucionId,
            Motivo = motivo,
            DireccionIp = actor.DireccionIp,
        });

    private async Task InvalidarCachesAsync(Institucion institucion, CancellationToken cancelacion)
    {
        await cache.InvalidarAsync(null, ClavesDeCache.Subdominio(institucion.Subdominio), cancelacion);
        await cache.InvalidarAsync(institucion.Id, ClavesDeCache.Identidad(institucion.Id), cancelacion);
    }

    /// <summary>Publica el correo del administrador; sin servidor de trabajos queda <c>pendiente</c> y el barrido (P025) lo publica.</summary>
    private async Task PublicarSinFallarAsync(CancellationToken cancelacion)
    {
        try
        {
            await bandeja.PublicarPendientesAsync(cancelacion);
        }
        catch (InvalidOperationException)
        {
            // El mensaje no se pierde: el barrido recurrente lo recupera.
        }
    }

    private async Task<ListaDeInstituciones> ArmarListaAsync(string? termino, int pagina, int tamano, CancellationToken cancelacion)
    {
        var instituciones = await repositorio.ListarAsync(termino, pagina, tamano, cancelacion);
        var superadministradores = await repositorio.ContarSuperadministradoresActivosAsync(cancelacion);
        var conAdministrador = await repositorio.IdsConAdministradorAsync(cancelacion);
        return new ListaDeInstituciones([.. instituciones.Select(i => ADto(i, conAdministrador.Contains(i.Id)))], superadministradores);
    }

    private InstitucionDePlataforma ADto(Institucion i, bool tieneAdministrador)
        => new(i.Id, i.Nombre, i.Tipo, i.Subdominio, i.Estado, tieneAdministrador, UrlDelLogotipo(i), i.ColorInstitucional);

    /// <summary>Si la institución ya tiene administrador (T149): su invitación de administrador ya fue activada.</summary>
    private async Task<InstitucionDePlataforma> ADtoConsultandoAsync(Institucion i, CancellationToken cancelacion)
        => ADto(i, (await repositorio.IdsConAdministradorAsync(cancelacion)).Contains(i.Id));

    private string? UrlDelLogotipo(Institucion i) => i.LogotipoClave is null ? null : almacen.UrlPublica(i.LogotipoClave);

    private sealed class InstitucionInexistenteException : Exception;
}
