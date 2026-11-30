using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Cifrado;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Recuperación de contraseña con un enlace por correo (T112, FR-019, P072). El token no se guarda: lo firma un HMAC de la
/// institución sobre el usuario, el vencimiento y el sello de seguridad de la cuenta (<see cref="TokenDeRecuperacion"/>), así que
/// vence a los 30 minutos y deja de valer al cambiar la contraseña. La solicitud no revela si el correo existe.
/// </summary>
public sealed class ServicioDeRecuperacionDeContrasena(
    UserManager<Usuario> usuarios,
    MesaPartesDbContext db,
    CalculadorDeIndiceCiego indices,
    IContextoDeInstitucion contexto,
    ISesiones sesiones,
    IBandejaDeSalida bandeja,
    IConstructorDeEnlaces enlaces,
    IRegistroDeAuditoria auditoria,
    AplicadorDeContrasena contrasenas,
    SeguridadOptions opciones,
    IReloj reloj) : IRecuperacionDeContrasena
{
    private const string SubdominioDeLaPlataforma = "admin";

    private static ErrorDeDominio TokenInvalido => ErrorDeDominio.Validacion(
        "token_invalido", "El enlace no es válido o ya venció. Solicite uno nuevo desde «¿Olvidó su contraseña?».");

    public async Task SolicitarAsync(string correo, string? direccionIp, CancellationToken cancelacion)
    {
        if (!Application.Administracion.ReglasDeInvitaciones.EsCorreoValido(correo))
        {
            return;
        }

        var correoIdx = indices.DeCorreo(correo);
        var usuario = await db.Set<Usuario>().AsNoTracking()
            .FirstOrDefaultAsync(u => u.CorreoIdx == correoIdx && u.Estado == Usuario.EstadoActivo, cancelacion);
        if (usuario?.Correo is null)
        {
            return;
        }

        var vence = reloj.AhoraUtc + opciones.VigenciaDelEnlaceDeRecuperacion;
        var firma = Firmar(usuario.Id, vence, usuario.SecurityStamp);
        var subdominio = contexto.EsPlataforma
            ? SubdominioDeLaPlataforma
            : await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == contexto.InstitucionId).Select(i => i.Subdominio).FirstAsync(cancelacion);
        bandeja.Encolar(
            CanalDeMensaje.Correo,
            PlantillasDeMensajes.RestablecerContrasena,
            usuario.Correo,
            new Dictionary<string, string>
            {
                ["enlace"] = enlaces.EnlaceDeRestablecimiento(subdominio, TokenDeRecuperacion.Armar(usuario.Id, vence, firma)),
                ["minutos"] = ((int)opciones.VigenciaDelEnlaceDeRecuperacion.TotalMinutes).ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
        await db.SaveChangesAsync(cancelacion);
        await bandeja.PublicarSinFallarAsync(cancelacion);
    }

    public async Task<Resultado> RestablecerAsync(string token, string contrasenaNueva, string? direccionIp, CancellationToken cancelacion)
    {
        var partes = TokenDeRecuperacion.Leer(token);
        if (partes is null || !TokenDeRecuperacion.EstaVigente(partes.Vence, reloj.AhoraUtc))
        {
            return Resultado.Fallo(TokenInvalido);
        }

        var usuario = await usuarios.FindByIdAsync(partes.UsuarioId.ToString("D"));
        if (usuario is null || usuario.Estado != Usuario.EstadoActivo)
        {
            return Resultado.Fallo(TokenInvalido);
        }

        var esperada = Firmar(usuario.Id, partes.Vence, usuario.SecurityStamp);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(esperada), Encoding.UTF8.GetBytes(partes.Firma)))
        {
            return Resultado.Fallo(TokenInvalido);
        }

        if (!await contrasenas.EsValidaAsync(usuario, contrasenaNueva))
        {
            return Resultado.Fallo(AplicadorDeContrasena.ContrasenaInsegura);
        }

        await contrasenas.AplicarAsync(usuario, contrasenaNueva);
        // La persona demostró que controla su correo: se levanta el bloqueo por intentos fallidos y se cierran todas sus sesiones.
        await usuarios.ResetAccessFailedCountAsync(usuario);
        await usuarios.SetLockoutEndDateAsync(usuario, null);
        await sesiones.RevocarDeUsuarioAsync(usuario.Id, null, "contrasena_restablecida", cancelacion);
        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.ContrasenaRestablecida, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuario.Id,
            EntidadTipo = "usuario",
            EntidadId = usuario.Id,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        return Resultado.Exito();
    }

    private string Firmar(Guid usuarioId, DateTimeOffset vence, string? selloDeSeguridad)
        => indices.Calcular(TokenDeRecuperacion.TextoAFirmar(usuarioId, vence), selloDeSeguridad ?? string.Empty);
}
