using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Configuracion;
using MesaPartes.Domain.Identidad;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>Casos de uso de la cuenta propia: ver sus datos y cambiar la contraseña (T112, FR-045).</summary>
public sealed class ServicioDeCuenta(
    UserManager<Usuario> usuarios,
    MesaPartesDbContext db,
    IContextoDeInstitucion contexto,
    ISesiones sesiones,
    IBandejaDeSalida bandeja,
    IRegistroDeAuditoria auditoria,
    AplicadorDeContrasena contrasenas,
    VerificadorDeSegundoFactor segundoFactor) : ICuenta
{
    private const string NombreDeLaPlataforma = "Mesa de Partes Virtual (plataforma)";

    public async Task<Resultado<DatosDeCuenta>> ObtenerAsync(Guid usuarioId, string rol, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo<DatosDeCuenta>(ErrorDeDominio.NoEncontrado("no_encontrado", "La cuenta no existe."));
        }

        // T168: el área solo existe para el personal; la consulta va por la institución activa (filtro global) y solo del perfil activo.
        string? areaNombre = null;
        if (Roles.EsDePersonal(rol))
        {
            areaNombre = await (
                from perfil in db.Set<PerfilPersonal>().AsNoTracking()
                join area in db.Set<Area>().AsNoTracking() on perfil.AreaId equals area.Id
                where perfil.UsuarioId == usuarioId && perfil.InstitucionId == contexto.InstitucionId && perfil.Estado == EstadoDePerfil.Activo
                select area.Nombre).FirstOrDefaultAsync(cancelacion);
        }

        // T175: la casilla de la persona en la institución activa (filtro global); solo cuenta la que está activa.
        // T520 (FR-334): el ámbito de plataforma no tiene institución y su filtro lanza excepción; el superadministrador no tiene casilla.
        var tieneCasilla = !contexto.EsPlataforma
            && await db.Set<Casilla>().AsNoTracking().AnyAsync(c => c.UsuarioId == usuarioId && c.Estado == Casilla.EstadoActiva, cancelacion);

        return Resultado.Exito(new DatosDeCuenta(
            ReglasDeCuenta.EnmascararDni(usuario.Dni ?? string.Empty),
            usuario.Nombres ?? string.Empty,
            Application.Administracion.ReglasDeInvitaciones.EnmascararCorreo(usuario.Correo ?? string.Empty),
            string.IsNullOrEmpty(usuario.Celular) ? null : Application.Administracion.ReglasDeInvitaciones.EnmascararCelular(usuario.Celular),
            usuario.CorreoVerificado,
            usuario.CelularVerificado,
            usuario.ContrasenaCambiadaEn,
            usuario.TwoFactorEnabled,
            ReglasDeSegundoFactor.EsObligatorio(rol),
            [rol],
            areaNombre,
            tieneCasilla));
    }

    public async Task<Resultado> CambiarContrasenaAsync(
        Guid usuarioId, Guid sesionId, string contrasenaActual, string contrasenaNueva, string? codigoSegundoFactor,
        string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo(ErrorDeDominio.NoEncontrado("no_encontrado", "La cuenta no existe."));
        }

        if (!await usuarios.CheckPasswordAsync(usuario, contrasenaActual))
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("credenciales_invalidas", "La contraseña actual no es correcta."));
        }

        if (!await contrasenas.EsValidaAsync(usuario, contrasenaNueva))
        {
            return Resultado.Fallo(AplicadorDeContrasena.ContrasenaInsegura);
        }

        if (usuario.TwoFactorEnabled && !await segundoFactor.VerificarAsync(usuario, codigoSegundoFactor))
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("codigo_invalido", "El código de la aplicación autenticadora no es correcto o ya se usó. Espere al código siguiente."));
        }

        await contrasenas.AplicarAsync(usuario, contrasenaNueva);
        await sesiones.RevocarDeUsuarioAsync(usuario.Id, sesionId, "contrasena_cambiada", cancelacion);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.ContrasenaCambiada, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuario.Id,
            EntidadTipo = "usuario",
            EntidadId = usuario.Id,
            DireccionIp = direccionIp,
        });
        if (usuario.Correo is { } correo)
        {
            var institucion = contexto.EsPlataforma
                ? NombreDeLaPlataforma
                : await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == contexto.InstitucionId).Select(i => i.Nombre).FirstAsync(cancelacion);
            bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.ContrasenaCambiada, correo,
                new Dictionary<string, string> { ["institucion"] = institucion });
        }

        await db.SaveChangesAsync(cancelacion);
        await bandeja.PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito();
    }
}
