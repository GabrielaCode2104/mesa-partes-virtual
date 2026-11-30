using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Cuenta;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Auditoria;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;
using MesaPartes.Infrastructure.Mensajeria;
using MesaPartes.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>Configuración del segundo factor de la propia cuenta (T063, FR-021 a FR-023).</summary>
public sealed class ServicioDeSegundoFactor(
    UserManager<Usuario> usuarios,
    AlmacenDeUsuarios<MesaPartesDbContext> almacen,
    MesaPartesDbContext db,
    ISesiones sesiones,
    IRegistroDeAuditoria auditoria,
    IReloj reloj,
    VerificadorDeSegundoFactor verificador,
    IServiceProvider servicios,
    IContextoDeInstitucion contexto) : ISegundoFactorDeCuenta
{
    private const string NombreDeLaPlataforma = "Mesa de Partes Virtual (plataforma)";

    public async Task<Resultado<ConfiguracionDeSegundoFactor>> IniciarConfiguracionAsync(Guid usuarioId, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo<ConfiguracionDeSegundoFactor>(ErrorDeDominio.NoEncontrado("no_encontrado", "La cuenta no existe."));
        }

        if (usuario.TwoFactorEnabled)
        {
            return Resultado.Fallo<ConfiguracionDeSegundoFactor>(
                ErrorDeDominio.Prohibido("accion_no_permitida", "El segundo factor ya está activo."));
        }

        usuario.UltimoPasoTotp = null; // clave nueva: ningún paso anterior cuenta
        await usuarios.ResetAuthenticatorKeyAsync(usuario);
        var clave = (await usuarios.GetAuthenticatorKeyAsync(usuario))!;

        // T148 (P063): el emisor distingue la plataforma de cada institución y la cuenta es el correo, nunca el DNI.
        var emisor = usuario.InstitucionId is { } institucionId
            ? ConstructorDeUriOtpauth.EmisorDeInstitucion(
                await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == institucionId).Select(i => i.Subdominio).SingleAsync(cancelacion))
            : ConstructorDeUriOtpauth.EmisorDePlataforma;
        var uri = ConstructorDeUriOtpauth.Construir(emisor, usuario.Correo!, clave, Totp.Digitos, Totp.PasoEnSegundos);
        var manual = string.Join(' ', Enumerable.Range(0, (clave.Length + 3) / 4).Select(i => clave.Substring(i * 4, Math.Min(4, clave.Length - (i * 4)))));
        return Resultado.Exito(new ConfiguracionDeSegundoFactor(manual, uri));
    }

    public async Task<Resultado<IReadOnlyList<string>>> ConfirmarAsync(
        Guid usuarioId, Guid? sesionId, string codigo, string? direccionIp, CancellationToken cancelacion)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo<IReadOnlyList<string>>(ErrorDeDominio.NoEncontrado("no_encontrado", "La cuenta no existe."));
        }

        var clave = usuario.TwoFactorEnabled ? null : await usuarios.GetAuthenticatorKeyAsync(usuario);
        if (clave is null)
        {
            return Resultado.Fallo<IReadOnlyList<string>>(
                ErrorDeDominio.Prohibido("accion_no_permitida", "Primero inicie la configuración del segundo factor."));
        }

        var paso = Totp.Validar(clave, codigo, reloj.AhoraUtc, usuario.UltimoPasoTotp);
        if (paso is null)
        {
            await usuarios.AccessFailedAsync(usuario);
            return Resultado.Fallo<IReadOnlyList<string>>(ErrorDeDominio.Validacion("codigo_invalido", "El código no es correcto."));
        }

        var codigos = CodigosDeRecuperacion.Generar();
        await almacen.ReplaceCodesAsync(usuario, codigos, cancelacion);
        usuario.TwoFactorEnabled = true;
        usuario.UltimoPasoTotp = paso;
        var guardado = await usuarios.UpdateAsync(usuario);
        if (!guardado.Succeeded)
        {
            return Resultado.Fallo<IReadOnlyList<string>>(ErrorDeDominio.Validacion("codigo_invalido", "El código no es correcto."));
        }

        if (sesionId is { } id)
        {
            await sesiones.ActivarAsync(id, cancelacion);
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.SegundoFactorActivado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuario.Id,
            EntidadTipo = "usuario",
            EntidadId = usuario.Id,
            DireccionIp = direccionIp,
        });
        await db.SaveChangesAsync(cancelacion);
        return Resultado.Exito(codigos);
    }

    public async Task<Resultado> DesactivarAsync(
        Guid usuarioId, string rol, string contrasenaActual, string codigo, string? direccionIp, CancellationToken cancelacion)
    {
        if (!ReglasDeSegundoFactor.PuedeDesactivarlo(rol))
        {
            return Resultado.Fallo(ErrorDeDominio.Prohibido(
                "segundo_factor_obligatorio", "El personal y los superadministradores no pueden desactivar la verificación en dos pasos."));
        }

        var usuario = await usuarios.FindByIdAsync(usuarioId.ToString("D"));
        if (usuario is null)
        {
            return Resultado.Fallo(ErrorDeDominio.NoEncontrado("no_encontrado", "La cuenta no existe."));
        }

        if (!usuario.TwoFactorEnabled)
        {
            return Resultado.Exito(); // ya está desactivado: no hay nada que hacer ni que auditar
        }

        if (!await usuarios.CheckPasswordAsync(usuario, contrasenaActual))
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("credenciales_invalidas", "La contraseña actual no es correcta."));
        }

        if (!await verificador.VerificarAsync(usuario, codigo))
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("codigo_invalido", "El código de la aplicación autenticadora no es correcto o ya se usó. Espere al código siguiente."));
        }

        // Sin segundo factor no quedan ni la clave ni los códigos de recuperación: si se vuelve a activar se generan nuevos.
        await almacen.ReplaceCodesAsync(usuario, [], cancelacion);
        usuario.ClaveAutenticadorCifrada = null;
        usuario.UltimoPasoTotp = null;
        usuario.TwoFactorEnabled = false;
        var guardado = await usuarios.UpdateAsync(usuario);
        if (!guardado.Succeeded)
        {
            return Resultado.Fallo(ErrorDeDominio.Validacion("codigo_invalido", "No se pudo desactivar. Inténtelo de nuevo."));
        }

        auditoria.Registrar(new SolicitudDeAuditoria(CatalogoDeAcciones.SegundoFactorDesactivado, ResultadoDeAuditoria.Exito)
        {
            ActorUsuarioId = usuario.Id,
            EntidadTipo = "usuario",
            EntidadId = usuario.Id,
            Motivo = "desactivado_por_la_persona",
            DireccionIp = direccionIp,
        });

        // T157 (P074): aviso por correo, sin datos de la persona ni códigos, por si la desactivación no la hizo ella.
        // La bandeja se pide aquí y no en el constructor: los anfitriones de prueba que solo montan el inicio de sesión no la registran.
        var bandeja = servicios.GetRequiredService<IBandejaDeSalida>();
        if (usuario.Correo is { } correo)
        {
            var institucion = contexto.EsPlataforma
                ? NombreDeLaPlataforma
                : await db.Set<Institucion>().AsNoTracking().Where(i => i.Id == contexto.InstitucionId).Select(i => i.Nombre).FirstAsync(cancelacion);
            bandeja.Encolar(CanalDeMensaje.Correo, PlantillasDeMensajes.SegundoFactorDesactivado, correo,
                new Dictionary<string, string> { ["institucion"] = institucion });
        }

        await db.SaveChangesAsync(cancelacion);
        await bandeja.PublicarSinFallarAsync(cancelacion);
        return Resultado.Exito();
    }
}
