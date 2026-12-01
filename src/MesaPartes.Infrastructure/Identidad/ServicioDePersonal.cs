using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Invitaciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Personal de la institución del contexto (T123, FR-028, FR-029). El alta crea la invitación; el perfil nace al activarla. La baja
/// conserva el perfil (historial), el perfil de administrado y la casilla, y revoca las sesiones.
/// </summary>
public sealed class ServicioDePersonal(
    MesaPartesDbContext db,
    IInvitaciones invitaciones,
    ISesiones sesiones,
    IRegistroDeAuditoria auditoria,
    IReloj reloj) : IPersonal
{
    private static readonly ErrorDeDominio NoExiste = ErrorDeDominio.NoEncontrado("no_encontrado", "La persona no existe en el personal de esta institución.");

    private static readonly ErrorDeDominio AreaNoDisponible = ErrorDeDominio.Validacion(
        "validacion", "El área no existe o está desactivada. Elija un área activa de la lista.");

    public async Task<IReadOnlyList<PersonalVista>> ListarAsync(Guid actorId, CancellationToken cancelacion)
    {
        var perfiles = await db.Set<PerfilPersonal>().AsNoTracking().ToListAsync(cancelacion);
        var ids = perfiles.Select(p => p.UsuarioId).ToList();
        var cuentas = (await db.Set<Usuario>().AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(cancelacion))
            .ToDictionary(u => u.Id);
        var areas = await db.Set<Area>().AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, cancelacion);
        var ahora = reloj.AhoraUtc;
        var pendientes = await db.Set<Invitacion>().AsNoTracking().Where(i => i.UsadaEn == null && i.ExpiraEn > ahora).ToListAsync(cancelacion);

        var filas = new List<PersonalVista>();
        foreach (var perfil in perfiles)
        {
            cuentas.TryGetValue(perfil.UsuarioId, out var cuenta);
            filas.Add(new PersonalVista(
                perfil.UsuarioId, cuenta?.Nombres ?? string.Empty, perfil.Rol, perfil.AreaId,
                NombreDelArea(areas, perfil.AreaId), EstadoDelContrato(perfil.Estado), cuenta?.TwoFactorEnabled ?? false));
        }

        // Una invitación vigente sin activar: sin cuenta aún, su identificador hace de identificador de la fila (solo se muestra).
        filas.AddRange(pendientes.Select(i => new PersonalVista(
            i.UsuarioId ?? i.Id, i.NombresEnClaro ?? string.Empty, i.Rol, i.AreaId, NombreDelArea(areas, i.AreaId), "invitado")));
        return MarcaDeUsted.Marcar(OrdenDePersonal.Ordenar(filas), actorId);
    }

    public async Task<Resultado<PersonalVista>> InvitarAsync(
        Guid actorId, string? nombres, string? correo, string? rol, Guid? areaId, string? direccionIp, CancellationToken cancelacion)
    {
        var error = ReglasDePersonal.Validar(rol, areaId);
        if (error is not null)
        {
            return Resultado.Fallo<PersonalVista>(error);
        }

        var nombresLimpios = nombres?.Trim() ?? string.Empty;
        if (nombresLimpios.Length is < 2 or > 150 || !ReglasDeInvitaciones.EsCorreoValido(correo?.Trim()))
        {
            return Resultado.Fallo<PersonalVista>(ErrorDeDominio.Validacion("validacion", "Revise los nombres (de 2 a 150 caracteres) y el correo de la persona."));
        }

        string? nombreDelArea = null;
        if (areaId is { } id)
        {
            var area = await db.Set<Area>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Activa, cancelacion);
            if (area is null)
            {
                return Resultado.Fallo<PersonalVista>(AreaNoDisponible);
            }

            nombreDelArea = area.Nombre;
        }

        var creada = await invitaciones.CrearAsync(new NuevaInvitacion(rol!, nombresLimpios, correo!.Trim(), areaId, actorId), cancelacion);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<PersonalVista>(creada.Error!);
        }

        var cuentaExistente = await db.Set<Invitacion>().AsNoTracking()
            .Where(i => i.Id == creada.Valor.Id).Select(i => i.UsuarioId).SingleAsync(cancelacion);
        Auditar(CatalogoDeAcciones.PersonalAlta, actorId, creada.Valor.Id, "invitacion", direccionIp);
        await db.SaveChangesAsync(cancelacion);
        return Resultado.Exito(new PersonalVista(cuentaExistente ?? creada.Valor.Id, nombresLimpios, rol!, areaId, nombreDelArea, "invitado"));
    }

    public async Task<Resultado<PersonalVista>> ModificarAsync(
        Guid actorId, Guid usuarioId, string? rol, Guid? areaId, string? direccionIp, CancellationToken cancelacion)
    {
        var perfil = await db.Set<PerfilPersonal>().FirstOrDefaultAsync(p => p.UsuarioId == usuarioId && p.Estado != EstadoDePerfil.DeBaja, cancelacion);
        if (perfil is null)
        {
            return Resultado.Fallo<PersonalVista>(NoExiste);
        }

        var rechazo = await ProtegerAlAdministradorAsync(perfil, actorId, rol, CatalogoDeAcciones.PersonalModificado, direccionIp, cancelacion);
        if (rechazo is not null)
        {
            return Resultado.Fallo<PersonalVista>(rechazo);
        }

        string? nombreDelArea = null;
        if (areaId is { } id)
        {
            var area = await db.Set<Area>().AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.Activa, cancelacion);
            if (area is null)
            {
                return Resultado.Fallo<PersonalVista>(AreaNoDisponible);
            }

            nombreDelArea = area.Nombre;
        }

        var rolAnterior = perfil.Rol;
        var modificado = perfil.Modificar(rol ?? string.Empty, areaId);
        if (modificado.EsFallo)
        {
            return Resultado.Fallo<PersonalVista>(modificado.Error!);
        }

        Auditar(CatalogoDeAcciones.PersonalModificado, actorId, perfil.UsuarioId, "usuario", direccionIp);
        if (rolAnterior != perfil.Rol)
        {
            Auditar(CatalogoDeAcciones.PersonalRolCambiado, actorId, perfil.UsuarioId, "usuario", direccionIp);
        }

        await db.SaveChangesAsync(cancelacion);
        if (rolAnterior != perfil.Rol)
        {
            // Las sesiones abiertas llevan el rol anterior: la persona vuelve a iniciar sesión con el nuevo.
            await sesiones.RevocarDeUsuarioAsync(perfil.UsuarioId, null, "rol_cambiado", cancelacion);
        }

        var cuenta = await db.Set<Usuario>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId, cancelacion);
        return Resultado.Exito(new PersonalVista(
            perfil.UsuarioId, cuenta?.Nombres ?? string.Empty, perfil.Rol, perfil.AreaId, nombreDelArea, EstadoDelContrato(perfil.Estado),
            cuenta?.TwoFactorEnabled ?? false));
    }

    public async Task<Resultado> DarDeBajaAsync(Guid actorId, Guid usuarioId, string? direccionIp, CancellationToken cancelacion)
    {
        var perfil = await db.Set<PerfilPersonal>().FirstOrDefaultAsync(p => p.UsuarioId == usuarioId, cancelacion);
        if (perfil is null)
        {
            return Resultado.Fallo(NoExiste);
        }

        if (perfil.Estado != EstadoDePerfil.DeBaja)
        {
            var rechazo = await ProtegerAlAdministradorAsync(perfil, actorId, null, CatalogoDeAcciones.PersonalBaja, direccionIp, cancelacion);
            if (rechazo is not null)
            {
                return Resultado.Fallo(rechazo);
            }

            perfil.DarDeBaja();
            Auditar(CatalogoDeAcciones.PersonalBaja, actorId, perfil.UsuarioId, "usuario", direccionIp);
            await db.SaveChangesAsync(cancelacion);
        }

        await sesiones.RevocarDeUsuarioAsync(perfil.UsuarioId, null, "baja", cancelacion);
        return Resultado.Exito();
    }

    /// <summary>
    /// P077: aplica la protección del administrador (no actuar sobre uno mismo y conservar al menos un administrador activo). Si la
    /// rechaza, deja el intento en la auditoría con resultado «fallo» y el código como motivo, y devuelve el error (409).
    /// </summary>
    private async Task<ErrorDeDominio?> ProtegerAlAdministradorAsync(
        PerfilPersonal perfil, Guid actorId, string? rolNuevo, string accion, string? direccionIp, CancellationToken cancelacion)
    {
        var otros = await db.Set<PerfilPersonal>().AsNoTracking().CountAsync(
            p => p.UsuarioId != perfil.UsuarioId && p.Rol == Roles.AdministradorDeInstitucion && p.Estado == EstadoDePerfil.Activo, cancelacion);
        var error = ReglasDePersonal.ValidarProteccionDelAdministrador(actorId, perfil.UsuarioId, perfil.Rol, rolNuevo, otros);
        if (error is not null)
        {
            Auditar(accion, actorId, perfil.UsuarioId, "usuario", direccionIp, ResultadoDeAuditoria.Fallo, error.Codigo);
            await db.SaveChangesAsync(cancelacion);
        }

        return error;
    }

    private void Auditar(
        string accion, Guid actorId, Guid entidadId, string entidadTipo, string? direccionIp,
        string resultado = ResultadoDeAuditoria.Exito, string? motivo = null)
        => auditoria.Registrar(new SolicitudDeAuditoria(accion, resultado)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = entidadTipo,
            EntidadId = entidadId,
            Motivo = motivo,
            DireccionIp = direccionIp,
        });

    private static string? NombreDelArea(Dictionary<Guid, string> areas, Guid? areaId)
        => areaId is { } id && areas.TryGetValue(id, out var nombre) ? nombre : null;

    private static string EstadoDelContrato(EstadoDePerfil estado) => estado switch
    {
        EstadoDePerfil.Invitado => "invitado",
        EstadoDePerfil.Activo => "activo",
        _ => "de_baja",
    };
}

/// <summary>
/// Búsqueda de un administrado por DNI exacto para restablecerle el segundo factor (T123, FR-023). El DNI no se guarda en la
/// auditoría; cada búsqueda queda registrada, también la que no encuentra a nadie.
/// </summary>
public sealed class ServicioDeBusquedaDeAdministrados(
    UserManager<Usuario> usuarios, CalculadorDeIndiceCiego indices, MesaPartesDbContext db, IRegistroDeAuditoria auditoria)
    : IBusquedaDeAdministrados
{
    public async Task<Resultado<AdministradoEncontrado>> BuscarAsync(Guid actorId, string? dni, string? direccionIp, CancellationToken cancelacion)
    {
        var error = ReglasDeBusquedaDeAdministrados.ValidarDni(dni);
        if (error is not null)
        {
            return Resultado.Fallo<AdministradoEncontrado>(error);
        }

        // El filtro global de la institución deja fuera las cuentas de otras instituciones y las de la plataforma.
        var usuario = await usuarios.FindByNameAsync(indices.DeDni(dni!));
        auditoria.Registrar(new SolicitudDeAuditoria(
            CatalogoDeAcciones.AdministradoBusquedaParaRestablecimiento, usuario is null ? ResultadoDeAuditoria.Fallo : ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "usuario",
            EntidadId = usuario?.Id,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);

        return usuario is null || usuario.EsSuperadministrador
            ? Resultado.Fallo<AdministradoEncontrado>(ErrorDeDominio.NoEncontrado("no_encontrado", "No hay ninguna persona con ese DNI en esta institución."))
            : Resultado.Exito(new AdministradoEncontrado(
                usuario.Id, usuario.Nombres ?? string.Empty, ReglasDeCuenta.EnmascararDni(dni!), usuario.TwoFactorEnabled));
    }
}
