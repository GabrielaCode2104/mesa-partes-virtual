using MesaPartes.Application.Autenticacion;
using MesaPartes.Application.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Persistencia;
using MesaPartes.Infrastructure.Persistencia.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Almacén de sesiones en PostgreSQL (T061). Toda consulta pasa por el filtro de institución opcional y por RLS: una
/// institución solo ve sus sesiones y el ámbito de plataforma solo las del superadministrador.
/// </summary>
public sealed class SesionesRepositorio(MesaPartesDbContext db) : ISesionesRepositorio
{
    public async Task AgregarAsync(SesionDeUsuario sesion, CancellationToken cancelacion)
    {
        db.Add(new Sesion
        {
            Id = sesion.Id,
            InstitucionId = sesion.InstitucionId,
            UsuarioId = sesion.UsuarioId,
            Rol = sesion.Rol,
            TokenHash = sesion.TokenHash,
            Estado = sesion.Estado,
            CreadaEn = sesion.CreadaEn,
            UltimoUso = sesion.UltimoUso,
            ExpiraInactividad = sesion.ExpiraInactividad,
            ExpiraAbsoluta = sesion.ExpiraAbsoluta,
        });
        await db.SaveChangesAsync(cancelacion);
    }

    public async Task<SesionDeUsuario?> ObtenerAsync(Guid id, CancellationToken cancelacion)
        => await db.Set<Sesion>()
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new SesionDeUsuario(
                s.Id, s.UsuarioId, s.InstitucionId, s.Rol, s.Estado, s.TokenHash, s.CreadaEn, s.UltimoUso, s.ExpiraInactividad, s.ExpiraAbsoluta))
            .SingleOrDefaultAsync(cancelacion);

    public async Task TocarAsync(Guid id, DateTimeOffset ahora, DateTimeOffset expiraInactividad, CancellationToken cancelacion)
        => await db.Set<Sesion>()
            .Where(s => s.Id == id && s.Estado != EstadosDeSesion.Revocada)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.UltimoUso, ahora).SetProperty(x => x.ExpiraInactividad, expiraInactividad), cancelacion);

    public async Task<bool> ActivarAsync(
        Guid id, DateTimeOffset ahora, DateTimeOffset expiraInactividad, DateTimeOffset expiraAbsoluta, CancellationToken cancelacion)
        => await db.Set<Sesion>()
            .Where(s => s.Id == id && (s.Estado == EstadosDeSesion.PendienteSegundoFactor || s.Estado == EstadosDeSesion.PendienteConfigurar))
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Estado, EstadosDeSesion.Activa)
                    .SetProperty(x => x.UltimoUso, ahora)
                    .SetProperty(x => x.ExpiraInactividad, expiraInactividad)
                    .SetProperty(x => x.ExpiraAbsoluta, expiraAbsoluta),
                cancelacion) == 1;

    public async Task<bool> PasarAConfigurarAsync(Guid id, CancellationToken cancelacion)
        => await db.Set<Sesion>()
            .Where(s => s.Id == id && s.Estado == EstadosDeSesion.PendienteSegundoFactor)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Estado, EstadosDeSesion.PendienteConfigurar), cancelacion) == 1;

    public Task<IReadOnlyList<SesionRevocada>> RevocarAsync(Guid id, DateTimeOffset ahora, string motivo, CancellationToken cancelacion)
        => RevocarDondeAsync(db.Set<Sesion>().Where(s => s.Id == id), ahora, motivo, cancelacion);

    public Task<IReadOnlyList<SesionRevocada>> RevocarDeUsuarioAsync(
        Guid usuarioId, Guid? exceptoSesionId, DateTimeOffset ahora, string motivo, CancellationToken cancelacion)
        => RevocarDondeAsync(
            db.Set<Sesion>().Where(s => s.UsuarioId == usuarioId && (exceptoSesionId == null || s.Id != exceptoSesionId)),
            ahora, motivo, cancelacion);

    public Task<IReadOnlyList<SesionRevocada>> RevocarDeInstitucionAsync(
        Guid institucionId, DateTimeOffset ahora, string motivo, CancellationToken cancelacion)
        => RevocarDondeAsync(db.Set<Sesion>().Where(s => s.InstitucionId == institucionId), ahora, motivo, cancelacion);

    private static async Task<IReadOnlyList<SesionRevocada>> RevocarDondeAsync(
        IQueryable<Sesion> candidatas, DateTimeOffset ahora, string motivo, CancellationToken cancelacion)
    {
        var sinRevocar = candidatas.Where(s => s.Estado != EstadosDeSesion.Revocada);
        var afectadas = await sinRevocar.Select(s => new SesionRevocada(s.Id, s.InstitucionId)).ToListAsync(cancelacion);
        if (afectadas.Count == 0)
        {
            return afectadas;
        }

        await sinRevocar.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.Estado, EstadosDeSesion.Revocada)
                .SetProperty(x => x.RevocadaEn, ahora)
                .SetProperty(x => x.MotivoRevocacion, motivo),
            cancelacion);
        return afectadas;
    }
}

/// <summary>Registro del servicio de sesiones.</summary>
public static class SesionesConfiguracion
{
    public static IServiceCollection AgregarSesiones(this IServiceCollection servicios, SeguridadOptions opciones)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(opciones);

        servicios.TryAddSingleton(opciones);
        servicios.TryAddScoped<ISesionesRepositorio, SesionesRepositorio>();
        servicios.TryAddScoped<ISesiones, Sesiones>();
        return servicios;
    }
}
