using MesaPartes.Application.Administracion;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Restablecimientos del segundo factor (T114, FR-023, FR-040). El del personal y el de un administrado los hace el administrador de
/// la institución dentro de su propia institución; el del administrador de la institución lo hace la plataforma solo con la función
/// <c>SECURITY DEFINER</c> <c>restablecer_segundo_factor_de_administrador</c>, que no entrega ningún dato de la institución.
/// </summary>
public sealed class RestablecimientosDeSegundoFactor(
    UserManager<Usuario> usuarios,
    AlmacenDeUsuarios<MesaPartesDbContext> almacen,
    MesaPartesDbContext db,
    ISesiones sesiones,
    IRegistroDeAuditoria auditoria,
    IProveedorDeRoles proveedorDeRoles,
    ICacheDeInstitucion cache,
    IReloj reloj) : IRestablecimientosDeSegundoFactor
{
    private static ErrorDeDominio SinSegundoFactor => ErrorDeDominio.Validacion(
        "sin_segundo_factor", "La persona no tiene la verificación en dos pasos activa; no hay nada que restablecer.");

    public async Task<Resultado> RestablecerDePersonalOAdministradoAsync(
        Guid actorId, Guid usuarioId, string? referenciaSolicitud, string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo(ErrorDeDominio.NoEncontrado("no_encontrado", "La persona no existe en esta institución."));
        }

        var rol = await proveedorDeRoles.ObtenerRolAsync(usuario.Id, usuario.InstitucionId, usuario.EsSuperadministrador, cancelacion);
        var error = ReglasDeRestablecimiento.ValidarParaAdministradorDeInstitucion(rol, referenciaSolicitud);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        if (!usuario.TwoFactorEnabled)
        {
            return Resultado.Fallo(SinSegundoFactor);
        }

        // Sin clave ni códigos: la persona debe configurar el segundo factor de nuevo (el personal, en su siguiente inicio de sesión).
        await almacen.ReplaceCodesAsync(usuario, [], cancelacion);
        usuario.ClaveAutenticadorCifrada = null;
        usuario.UltimoPasoTotp = null;
        usuario.TwoFactorEnabled = false;
        if (!(await usuarios.UpdateAsync(usuario)).Succeeded || !(await usuarios.UpdateSecurityStampAsync(usuario)).Succeeded)
        {
            throw new InvalidOperationException("No se pudo restablecer el segundo factor.");
        }

        await sesiones.RevocarDeUsuarioAsync(usuario.Id, null, "segundo_factor_restablecido", cancelacion);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.SegundoFactorRestablecidoPorAdministrador, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = actorId,
            ActorRol = Roles.AdministradorDeInstitucion,
            EntidadTipo = "usuario",
            EntidadId = usuario.Id,
            Motivo = ReglasDeRestablecimiento.NormalizarReferencia(referenciaSolicitud),
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        return Resultado.Exito();
    }

    public async Task<Resultado> RestablecerDeAdministradorAsync(
        Guid actorId, Guid institucionId, string? referenciaSolicitud, string? direccionIp, CancellationToken cancelacion)
    {
        var error = ReglasDeRestablecimiento.ValidarParaPlataforma(referenciaSolicitud);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var referencia = ReglasDeRestablecimiento.NormalizarReferencia(referenciaSolicitud)!;
        List<Guid> revocadas;
        try
        {
            revocadas = await db.Database
                .SqlQuery<Guid>($"""SELECT f AS "Value" FROM restablecer_segundo_factor_de_administrador({institucionId}, {actorId}, {referencia}, {reloj.AhoraUtc}) AS f""")
                .ToListAsync(cancelacion);
        }
        catch (PostgresException excepcion) when (excepcion.SqlState == PostgresErrorCodes.NoDataFound)
        {
            return Resultado.Fallo(ErrorDeDominio.NoEncontrado("no_encontrado", "La institución no existe o todavía no tiene administrador."));
        }
        catch (PostgresException excepcion) when (excepcion.MessageText.StartsWith("varios_administradores", StringComparison.Ordinal))
        {
            return Resultado.Fallo(ReglasDeRestablecimiento.VariosAdministradores);
        }
        catch (PostgresException excepcion) when (excepcion.MessageText.StartsWith("sin_segundo_factor", StringComparison.Ordinal))
        {
            return Resultado.Fallo(SinSegundoFactor);
        }

        // La función revocó las sesiones; falta invalidar de inmediato su caché (si no, valdrían hasta 30 segundos más).
        foreach (var sesionId in revocadas)
        {
            await cache.InvalidarAsync(institucionId, ClavesDeCache.Sesion(sesionId), cancelacion);
        }

        return Resultado.Exito();
    }
}
