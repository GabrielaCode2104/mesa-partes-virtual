using MesaPartes.Application.Codigos;
using MesaPartes.Application.Compartido;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Verificacion;
using MesaPartes.Infrastructure.Cifrado;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Almacén de códigos de verificación en PostgreSQL (T055). Los conteos por destino salen de las propias filas
/// (<c>destino_idx</c> y <c>creado_en</c>): valen para todas las réplicas y sobreviven a un reinicio. El destino nunca se
/// guarda: solo su índice ciego con la clave de la institución. Toda consulta pasa por el filtro de institución y por RLS.
/// </summary>
/// <remarks>
/// La limpieza de códigos vencidos (R-13) debe conservar las filas al menos tanto como
/// <c>SeguridadOptions.VentanaDeEnvios</c>, o los conteos por hora se reiniciarían.
/// </remarks>
public sealed class CodigosRepositorio(MesaPartesDbContext db, CalculadorDeIndiceCiego indices, IContextoDeInstitucion contexto)
    : ICodigosRepositorio
{
    public async Task<DateTimeOffset?> UltimoEnvioAsync(string canal, string destino, CancellationToken cancelacion)
    {
        var indice = IndiceDelDestino(canal, destino);
        return await db.Set<CodigoVerificacion>()
            .Where(c => c.Canal == canal && c.DestinoIdx == indice)
            .MaxAsync(c => (DateTimeOffset?)c.CreadoEn, cancelacion);
    }

    public async Task<int> ContarEnviosDesdeAsync(string canal, string destino, DateTimeOffset desde, CancellationToken cancelacion)
    {
        var indice = IndiceDelDestino(canal, destino);
        return await db.Set<CodigoVerificacion>()
            .CountAsync(c => c.Canal == canal && c.DestinoIdx == indice && c.CreadoEn >= desde, cancelacion);
    }

    public async Task ReemplazarAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string destino, NuevoCodigo nuevo, DateTimeOffset ahora,
        CancellationToken cancelacion)
    {
        var anteriores = await DelPropietario(propietario, canal, proposito)
            .Where(c => c.UsadoEn == null)
            .ToListAsync(cancelacion);
        foreach (var anterior in anteriores)
        {
            anterior.UsadoEn = ahora; // invalidado: el código nuevo reemplaza al anterior
        }

        db.Add(new CodigoVerificacion
        {
            Id = nuevo.Id,
            InstitucionId = contexto.InstitucionId,
            UsuarioId = propietario.UsuarioId,
            RegistroPendienteId = propietario.RegistroPendienteId,
            InvitacionId = propietario.InvitacionId,
            Canal = canal,
            Proposito = proposito,
            CodigoHash = nuevo.CodigoHash,
            DestinoIdx = IndiceDelDestino(canal, destino),
            CreadoEn = nuevo.CreadoEn,
            ExpiraEn = nuevo.ExpiraEn,
        });
        await db.SaveChangesAsync(cancelacion);
    }

    public async Task<CodigoGuardado?> ObtenerVigenteAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, CancellationToken cancelacion)
        => await DelPropietario(propietario, canal, proposito)
            .Where(c => c.UsadoEn == null)
            .OrderByDescending(c => c.CreadoEn)
            .Select(c => new CodigoGuardado(c.Id, c.CodigoHash, c.Intentos, c.ExpiraEn))
            .FirstOrDefaultAsync(cancelacion);

    public async Task<bool> CoincideElDestinoAsync(
        PropietarioDeCodigo propietario, string canal, string proposito, string destino, CancellationToken cancelacion)
    {
        var indice = IndiceDelDestino(canal, destino);
        var ultimo = await DelPropietario(propietario, canal, proposito)
            .Where(c => c.UsadoEn == null)
            .OrderByDescending(c => c.CreadoEn)
            .Select(c => c.DestinoIdx)
            .FirstOrDefaultAsync(cancelacion);
        return ultimo == indice;
    }

    public async Task<int> RegistrarIntentoFallidoAsync(Guid id, CancellationToken cancelacion)
    {
        await db.Set<CodigoVerificacion>()
            .Where(c => c.Id == id && c.UsadoEn == null)
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.Intentos, x => x.Intentos + 1), cancelacion);
        return await db.Set<CodigoVerificacion>().Where(c => c.Id == id).Select(c => c.Intentos).SingleAsync(cancelacion);
    }

    public async Task<bool> MarcarUsadoAsync(Guid id, DateTimeOffset ahora, CancellationToken cancelacion)
        => await db.Set<CodigoVerificacion>()
            .Where(c => c.Id == id && c.UsadoEn == null)
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.UsadoEn, ahora), cancelacion) == 1;

    private IQueryable<CodigoVerificacion> DelPropietario(PropietarioDeCodigo propietario, string canal, string proposito)
    {
        var usuario = propietario.UsuarioId;
        var registro = propietario.RegistroPendienteId;
        var invitacion = propietario.InvitacionId;
        return db.Set<CodigoVerificacion>().Where(c =>
            c.Canal == canal && c.Proposito == proposito
            && c.UsuarioId == usuario && c.RegistroPendienteId == registro && c.InvitacionId == invitacion);
    }

    private string IndiceDelDestino(string canal, string destino)
        => indices.Calcular($"destino|{canal}", destino);
}

/// <summary>Hash del código: HMAC con la clave de índice de la institución, ligado al identificador del código.</summary>
public sealed class HasherDeCodigos(CalculadorDeIndiceCiego indices) : IHasherDeCodigos
{
    public string Hash(Guid codigoId, string codigo) => indices.Calcular($"codigo|{codigoId:D}", codigo);
}

/// <summary>Registro del servicio de códigos de verificación.</summary>
public static class CodigosConfiguracion
{
    public static IServiceCollection AgregarCodigosDeVerificacion(this IServiceCollection servicios, SeguridadOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(opciones);

        servicios.TryAddSingleton(opciones);
        servicios.TryAddSingleton<IGeneradorDeCodigos>(_ => new GeneradorDeCodigosCriptografico(opciones.LongitudDelCodigo));
        servicios.TryAddScoped<ICodigosRepositorio, CodigosRepositorio>();
        servicios.TryAddScoped<IHasherDeCodigos, HasherDeCodigos>();
        servicios.TryAddScoped<ICodigosDeVerificacion, CodigosDeVerificacion>();
        return servicios;
    }
}
