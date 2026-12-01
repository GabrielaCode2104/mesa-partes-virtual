using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Domain.Invitaciones;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Validador de contraseñas de Identity (T063, R-06): aplica <see cref="PoliticaDeContrasena"/> (12 a 128 caracteres, lista de
/// contraseñas comunes, sin el DNI). Las reglas de composición por defecto de Identity están desactivadas.
/// </summary>
public sealed class ValidadorDeContrasena(PoliticaDeContrasena politica) : IPasswordValidator<Usuario>
{
    public Task<IdentityResult> ValidateAsync(UserManager<Usuario> manager, Usuario user, string? password)
    {
        ArgumentNullException.ThrowIfNull(user);
        var errores = politica.Validar(password, user.Dni);
        return Task.FromResult(errores.Count == 0
            ? IdentityResult.Success
            : IdentityResult.Failed([.. errores.Select(codigo => new IdentityError { Code = codigo, Description = codigo })]));
    }
}

/// <summary>
/// Rol con el que abre sesión una persona: superadministrador, el de la invitación de personal que activó o, si no hay
/// ninguna, administrado. Hasta que exista el perfil de personal (historia 3) la invitación usada es el registro del rol.
/// </summary>
public sealed class ProveedorDeRoles(MesaPartesDbContext db) : IProveedorDeRoles
{
    public async Task<string> ObtenerRolAsync(Guid usuarioId, Guid? institucionId, bool esSuperadministrador, CancellationToken cancelacion)
    {
        if (esSuperadministrador || institucionId is null)
        {
            return Roles.Superadministrador;
        }

        // El perfil de personal es la fuente del rol (T123): activo, su rol; invitado o de baja, administrado.
        var perfil = await db.Set<PerfilPersonal>().AsNoTracking()
            .Where(p => p.UsuarioId == usuarioId)
            .Select(p => new { p.Estado, p.Rol })
            .FirstOrDefaultAsync(cancelacion);
        if (perfil is not null)
        {
            return ReglasDeAccesoDelPersonal.RolEfectivo(perfil.Estado, perfil.Rol);
        }

        var rolDePersonal = await db.Set<Invitacion>()
            .Where(i => i.UsuarioId == usuarioId && i.UsadaEn != null)
            .OrderByDescending(i => i.UsadaEn)
            .Select(i => i.Rol)
            .FirstOrDefaultAsync(cancelacion);
        return rolDePersonal ?? Roles.Administrado;
    }
}

/// <summary>Inicio y cierre de sesión con Identity, sesiones de servidor y auditoría (T063).</summary>
public sealed class ServicioDeAutenticacion(
    UserManager<Usuario> usuarios,
    MesaPartesDbContext db,
    CalculadorDeIndiceCiego indices,
    ISesiones sesiones,
    IProveedorDeRoles proveedorDeRoles,
    IRegistroDeAuditoria auditoria,
    IReloj reloj,
    SeguridadOptions opciones) : IAutenticacion
{
    private static readonly string HashFicticio = new PasswordHasher<Usuario>().HashPassword(new Usuario(), "contrasena-ficticia-de-relleno");

    private static ErrorDeDominio CredencialesInvalidas
        => ErrorDeDominio.NoAutenticado("credenciales_invalidas", "El DNI o la contraseña no son correctos.");

    public async Task<Resultado<InicioDeSesion>> IniciarSesionAsync(
        string dni, string contrasena, string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByNameAsync(indices.DeDni(dni));
        if (usuario is null || usuario.Estado != Usuario.EstadoActivo)
        {
            // Se gasta el mismo tiempo que con una cuenta real para no revelar si el DNI existe.
            _ = new PasswordHasher<Usuario>().VerifyHashedPassword(new Usuario(), HashFicticio, contrasena);
            await RegistrarAsync(CatalogoDeAcciones.SesionFallida, ResultadoDeAuditoria.Fallo, usuario, direccionIp, "credenciales_invalidas", cancelacion);
            return Resultado.Fallo<InicioDeSesion>(CredencialesInvalidas);
        }

        if (await usuarios.IsLockedOutAsync(usuario))
        {
            await RegistrarAsync(CatalogoDeAcciones.SesionFallida, ResultadoDeAuditoria.Fallo, usuario, direccionIp, "cuenta_bloqueada", cancelacion);
            return Resultado.Fallo<InicioDeSesion>(CuentaBloqueada);
        }

        if (!await usuarios.CheckPasswordAsync(usuario, contrasena))
        {
            await RegistrarFalloDeCredencialAsync(usuario, direccionIp, cancelacion);
            return Resultado.Fallo<InicioDeSesion>(CredencialesInvalidas);
        }

        if (usuario.InstitucionId is not null && !await PuedeIniciarSesionAsync(usuario.Id, cancelacion))
        {
            // Personal dado de baja sin casilla (FR-029): no entra, y no se dice por qué para no revelar el estado de la cuenta.
            await RegistrarAsync(CatalogoDeAcciones.SesionFallida, ResultadoDeAuditoria.Fallo, usuario, direccionIp, "personal_de_baja", cancelacion);
            return Resultado.Fallo<InicioDeSesion>(CredencialesInvalidas);
        }

        await usuarios.ResetAccessFailedCountAsync(usuario);
        var rol = await proveedorDeRoles.ObtenerRolAsync(usuario.Id, usuario.InstitucionId, usuario.EsSuperadministrador, cancelacion);
        var estado = usuario.TwoFactorEnabled
            ? EstadosDeSesion.PendienteSegundoFactor
            : rol == Roles.Administrado ? EstadosDeSesion.Activa : EstadosDeSesion.PendienteConfigurar;

        var sesion = await sesiones.CrearAsync(usuario.Id, usuario.InstitucionId, rol, estado, cancelacion);
        await RegistrarAsync(CatalogoDeAcciones.SesionIniciada, ResultadoDeAuditoria.Exito, usuario, direccionIp, null, cancelacion, rol);
        return Resultado.Exito(new InicioDeSesion(sesion, usuario.Id, estado, rol));
    }

    public async Task<Resultado> VerificarSegundoFactorAsync(
        Guid sesionId, Guid usuarioId, string codigo, string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null || await usuarios.IsLockedOutAsync(usuario))
        {
            return Resultado.Fallo(usuario is null ? CodigoInvalido : CuentaBloqueada);
        }

        var clave = await usuarios.GetAuthenticatorKeyAsync(usuario);
        var paso = clave is null ? null : Totp.Validar(clave, codigo, reloj.AhoraUtc, usuario.UltimoPasoTotp);
        if (paso is null)
        {
            await RegistrarFalloDeCredencialAsync(usuario, direccionIp, cancelacion, "codigo_invalido");
            return Resultado.Fallo(CodigoInvalido);
        }

        // Se guarda el paso aceptado con el control de concurrencia de la fila: dos solicitudes con el mismo código no pasan.
        usuario.UltimoPasoTotp = paso;
        var guardado = await usuarios.UpdateAsync(usuario);
        if (!guardado.Succeeded)
        {
            return Resultado.Fallo(CodigoInvalido);
        }

        await usuarios.ResetAccessFailedCountAsync(usuario);
        if (!await sesiones.ActivarAsync(sesionId, cancelacion))
        {
            return Resultado.Fallo(CodigoInvalido);
        }

        await RegistrarAsync(CatalogoDeAcciones.SesionIniciada, ResultadoDeAuditoria.Exito, usuario, direccionIp, "segundo_factor", cancelacion);
        return Resultado.Exito();
    }

    public async Task<Resultado> UsarCodigoDeRecuperacionAsync(
        Guid sesionId, Guid usuarioId, string codigo, string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null || await usuarios.IsLockedOutAsync(usuario))
        {
            return Resultado.Fallo(usuario is null ? CodigoInvalido : CuentaBloqueada);
        }

        var canje = await usuarios.RedeemTwoFactorRecoveryCodeAsync(usuario, codigo);
        if (!canje.Succeeded)
        {
            await RegistrarFalloDeCredencialAsync(usuario, direccionIp, cancelacion, "codigo_invalido");
            return Resultado.Fallo(CodigoInvalido);
        }

        // El segundo factor queda desactivado y sin códigos: se debe configurar de nuevo (FR-023).
        await usuarios.SetTwoFactorEnabledAsync(usuario, false);
        await usuarios.ResetAccessFailedCountAsync(usuario);
        await sesiones.PasarAConfigurarAsync(sesionId, cancelacion);
        // Quien usa un código de recuperación perdió su dispositivo (o es un intruso): se cierran todas las demás sesiones (P027).
        await sesiones.RevocarDeUsuarioAsync(usuario.Id, sesionId, "codigo_de_recuperacion", cancelacion);
        await RegistrarAsync(CatalogoDeAcciones.SegundoFactorCodigoDeRecuperacionUsado, ResultadoDeAuditoria.Exito, usuario, direccionIp, null, cancelacion);
        await RegistrarAsync(CatalogoDeAcciones.SegundoFactorDesactivado, ResultadoDeAuditoria.Exito, usuario, direccionIp, "recuperacion", cancelacion);
        return Resultado.Exito();
    }

    public async Task CerrarSesionAsync(Guid sesionId, Guid usuarioId, string? direccionIp, CancellationToken cancelacion)
    {
        await sesiones.RevocarAsync(sesionId, "cierre", cancelacion);
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        await RegistrarAsync(CatalogoDeAcciones.SesionCerrada, ResultadoDeAuditoria.Exito, usuario, direccionIp, null, cancelacion);
    }

    public async Task<string?> ObtenerNombresAsync(Guid usuarioId, CancellationToken cancelacion)
        => (await usuarios.FindByIdAsync(usuarioId.ToString("D")))?.Nombres;

    private ErrorDeDominio CuentaBloqueada
        => ErrorDeDominio.Bloqueado("cuenta_bloqueada", MensajesDeAcceso.CuentaBloqueada(opciones.DuracionDelBloqueo));

    private static ErrorDeDominio CodigoInvalido
        => ErrorDeDominio.NoAutenticado("codigo_invalido", "El código no es correcto.");

    /// <summary>Aplica <see cref="ReglasDeAccesoDelPersonal.PuedeIniciarSesion"/> con el perfil de personal y la casilla de la cuenta.</summary>
    private async Task<bool> PuedeIniciarSesionAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        var estado = await db.Set<PerfilPersonal>().AsNoTracking()
            .Where(p => p.UsuarioId == usuarioId).Select(p => (EstadoDePerfil?)p.Estado).FirstOrDefaultAsync(cancelacion);
        if (estado != EstadoDePerfil.DeBaja)
        {
            return true; // sin perfil de baja la regla no impide nada: se evita consultar la casilla
        }

        var tieneCasilla = await db.Set<Casilla>().AnyAsync(c => c.UsuarioId == usuarioId, cancelacion);
        return ReglasDeAccesoDelPersonal.PuedeIniciarSesion(estado, tieneCasilla);
    }

    private async Task RegistrarFalloDeCredencialAsync(
        Usuario usuario, string? direccionIp, CancellationToken cancelacion, string motivo = "credenciales_invalidas")
    {
        await usuarios.AccessFailedAsync(usuario);
        await RegistrarAsync(CatalogoDeAcciones.SesionFallida, ResultadoDeAuditoria.Fallo, usuario, direccionIp, motivo, cancelacion);
        if (await usuarios.IsLockedOutAsync(usuario))
        {
            await RegistrarAsync(CatalogoDeAcciones.SesionBloqueo, ResultadoDeAuditoria.Fallo, usuario, direccionIp, "intentos_agotados", cancelacion);
        }
    }

    private async Task RegistrarAsync(
        string accion, string resultado, Usuario? usuario, string? direccionIp, string? motivo, CancellationToken cancelacion, string? rol = null)
    {
        auditoria.Registrar(new SolicitudDeAuditoria(accion, resultado)
        {
            ActorUsuarioId = accion == CatalogoDeAcciones.SesionFallida ? null : usuario?.Id,
            ActorRol = rol,
            EntidadTipo = usuario is null ? null : "usuario",
            EntidadId = usuario?.Id,
            Motivo = motivo,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
    }
}
