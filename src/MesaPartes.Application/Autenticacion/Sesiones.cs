using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Implementación de <see cref="ISesiones"/> (T061, R-03, R-10). La caché guarda la sesión 30 s con clave calificada por la
/// institución del contexto; las altas, activaciones y revocaciones la invalidan de inmediato. Las demás réplicas pueden
/// servir su copia local hasta 30 s: es el costo aceptado en R-10.
/// </summary>
public sealed class Sesiones(
    ISesionesRepositorio repositorio,
    ICacheDeInstitucion cache,
    IContextoDeInstitucion contexto,
    IReloj reloj,
    SeguridadOptions opciones) : ISesiones
{
    private const int BytesDelSecreto = 32; // 256 bits

    public async Task<SesionCreada> CrearAsync(
        Guid usuarioId, Guid? institucionId, string rol, string estadoInicial, CancellationToken cancelacion)
    {
        if (!Roles.EsValido(rol))
        {
            throw new ArgumentException($"El rol '{rol}' no es válido.", nameof(rol));
        }

        if (estadoInicial is not (EstadosDeSesion.Activa or EstadosDeSesion.PendienteSegundoFactor or EstadosDeSesion.PendienteConfigurar))
        {
            throw new ArgumentException($"El estado inicial '{estadoInicial}' no es válido.", nameof(estadoInicial));
        }

        if ((rol == Roles.Superadministrador) != (institucionId is null))
        {
            throw new ArgumentException("Solo el superadministrador tiene una sesión sin institución (FR-043).", nameof(institucionId));
        }

        var secreto = RandomNumberGenerator.GetBytes(BytesDelSecreto);
        var ahora = reloj.AhoraUtc;
        var (inactividad, duracion) = VigenciasDe(rol);
        if (EstadosDeSesion.EsPendiente(estadoInicial))
        {
            inactividad = duracion = opciones.DuracionDeSesionPendiente;
        }

        var sesion = new SesionDeUsuario(
            Guid.CreateVersion7(), usuarioId, institucionId, rol, estadoInicial, HashDelSecreto(secreto),
            ahora, ahora, ahora + inactividad, ahora + duracion);
        await repositorio.AgregarAsync(sesion, cancelacion);

        var cookie = $"{sesion.Id:N}.{Base64Url.EncodeToString(secreto)}";
        return new SesionCreada(sesion.Id, cookie, sesion.ExpiraAbsoluta);
    }

    public async Task<Resultado<SesionDeUsuario>> ValidarAsync(string? cookie, CancellationToken cancelacion)
    {
        if (!TryLeerCookie(cookie, out var id, out var secreto))
        {
            return NoAutenticado();
        }

        var institucionDelContexto = contexto.EsPlataforma ? (Guid?)null : contexto.InstitucionId;
        SesionDeUsuario sesion;
        try
        {
            // Una sesión inexistente lanza y no se cachea: así no se llena la caché con identificadores inventados.
            sesion = await cache.ObtenerOCrearAsync(
                institucionDelContexto,
                ClavesDeCache.Sesion(id),
                async ct => await repositorio.ObtenerAsync(id, ct) ?? throw new SesionInexistenteException(),
                ClavesDeCache.VigenciaDeSesion,
                cancelacion: cancelacion);
        }
        catch (SesionInexistenteException)
        {
            return NoAutenticado();
        }

        if (sesion.InstitucionId != institucionDelContexto
            || sesion.Estado == EstadosDeSesion.Revocada
            || !SecretoCoincide(sesion, secreto))
        {
            return NoAutenticado();
        }

        var ahora = reloj.AhoraUtc;
        if (ahora >= sesion.ExpiraInactividad || ahora >= sesion.ExpiraAbsoluta)
        {
            return NoAutenticado();
        }

        // Sesión pendiente: no se prolonga con actividad; solo vive DuracionDeSesionPendiente.
        if (!EstadosDeSesion.EsPendiente(sesion.Estado) && ahora - sesion.UltimoUso >= opciones.IntervaloDeActualizacionDeSesion)
        {
            var (inactividad, _) = VigenciasDe(sesion.Rol);
            var nuevaExpiracion = Min(ahora + inactividad, sesion.ExpiraAbsoluta);
            await repositorio.TocarAsync(sesion.Id, ahora, nuevaExpiracion, cancelacion);
            await cache.InvalidarAsync(institucionDelContexto, ClavesDeCache.Sesion(sesion.Id), cancelacion);
            sesion = sesion with { UltimoUso = ahora, ExpiraInactividad = nuevaExpiracion };
        }

        return Resultado.Exito(sesion);
    }

    public async Task<bool> ActivarAsync(Guid sesionId, CancellationToken cancelacion)
    {
        var actual = await repositorio.ObtenerAsync(sesionId, cancelacion);
        if (actual is null || !EstadosDeSesion.EsPendiente(actual.Estado))
        {
            return false;
        }

        var ahora = reloj.AhoraUtc;
        var (inactividad, duracion) = VigenciasDe(actual.Rol);
        var activada = await repositorio.ActivarAsync(sesionId, ahora, ahora + inactividad, ahora + duracion, cancelacion);
        await cache.InvalidarAsync(actual.InstitucionId, ClavesDeCache.Sesion(sesionId), cancelacion);
        return activada;
    }

    public async Task<bool> PasarAConfigurarAsync(Guid sesionId, CancellationToken cancelacion)
    {
        var actual = await repositorio.ObtenerAsync(sesionId, cancelacion);
        if (actual is null || actual.Estado != EstadosDeSesion.PendienteSegundoFactor)
        {
            return false;
        }

        var cambiada = await repositorio.PasarAConfigurarAsync(sesionId, cancelacion);
        await cache.InvalidarAsync(actual.InstitucionId, ClavesDeCache.Sesion(sesionId), cancelacion);
        return cambiada;
    }

    public async Task RevocarAsync(Guid sesionId, string motivo, CancellationToken cancelacion)
        => await InvalidarAsync(await repositorio.RevocarAsync(sesionId, reloj.AhoraUtc, motivo, cancelacion), cancelacion);

    public async Task<int> RevocarDeUsuarioAsync(
        Guid usuarioId, Guid? exceptoSesionId, string motivo, CancellationToken cancelacion)
    {
        var revocadas = await repositorio.RevocarDeUsuarioAsync(usuarioId, exceptoSesionId, reloj.AhoraUtc, motivo, cancelacion);
        await InvalidarAsync(revocadas, cancelacion);
        return revocadas.Count;
    }

    public async Task<int> RevocarDeInstitucionAsync(Guid institucionId, string motivo, CancellationToken cancelacion)
    {
        var revocadas = await repositorio.RevocarDeInstitucionAsync(institucionId, reloj.AhoraUtc, motivo, cancelacion);
        await InvalidarAsync(revocadas, cancelacion);
        await cache.InvalidarEtiquetaAsync(ClavesDeCache.EtiquetaDeInstitucion(institucionId), cancelacion);
        return revocadas.Count;
    }

    private async Task InvalidarAsync(IReadOnlyList<SesionRevocada> revocadas, CancellationToken cancelacion)
    {
        foreach (var revocada in revocadas)
        {
            await cache.InvalidarAsync(revocada.InstitucionId, ClavesDeCache.Sesion(revocada.Id), cancelacion);
        }
    }

    private (TimeSpan Inactividad, TimeSpan Duracion) VigenciasDe(string rol)
        => rol == Roles.Superadministrador
            ? (opciones.InactividadDelSuperadministrador, opciones.DuracionMaximaDelSuperadministrador)
            : Roles.EsDePersonal(rol)
                ? (opciones.InactividadDelPersonal, opciones.DuracionMaximaDelPersonal)
                : (opciones.InactividadDelAdministrado, opciones.DuracionMaximaDelAdministrado);

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;

    private static Resultado<SesionDeUsuario> NoAutenticado()
        => Resultado.Fallo<SesionDeUsuario>(ErrorDeDominio.NoAutenticado("no_autenticado", "La sesión no es válida."));

    private static string HashDelSecreto(byte[] secreto) => Base64Url.EncodeToString(SHA256.HashData(secreto));

    private static bool SecretoCoincide(SesionDeUsuario sesion, byte[] secreto)
        => CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(HashDelSecreto(secreto)), Encoding.ASCII.GetBytes(sesion.TokenHash));

    /// <summary>Lee <c>{id en hexadecimal}.{secreto en base64url de 256 bits}</c>.</summary>
    private static bool TryLeerCookie(string? cookie, out Guid id, out byte[] secreto)
    {
        id = Guid.Empty;
        secreto = [];
        if (string.IsNullOrEmpty(cookie) || cookie.Length > 128)
        {
            return false;
        }

        var punto = cookie.IndexOf('.', StringComparison.Ordinal);
        if (punto != 32 || !Guid.TryParseExact(cookie.AsSpan(0, punto), "N", out id))
        {
            return false;
        }

        var texto = cookie.AsSpan(punto + 1);
        var buffer = new byte[BytesDelSecreto];
        if (!Base64Url.IsValid(texto) || !Base64Url.TryDecodeFromChars(texto, buffer, out var escritos) || escritos != BytesDelSecreto)
        {
            return false;
        }

        secreto = buffer;
        return true;
    }

    private sealed class SesionInexistenteException : Exception;
}
