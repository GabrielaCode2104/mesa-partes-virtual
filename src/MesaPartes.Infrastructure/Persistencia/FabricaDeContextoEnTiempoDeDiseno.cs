using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Fábrica que usa <c>dotnet ef</c> en tiempo de diseño para crear <see cref="MesaPartesDbContext"/> (T038): sirve
/// para generar migraciones y scripts, nunca para ejecutar la aplicación. No abre ninguna conexión ni contiene
/// credenciales: la cadena de conexión es un marcador que solo hace falta para elegir el proveedor Npgsql. Las
/// migraciones se aplican con el rol <c>mpv_migrador</c> y una cadena tomada de los secretos.
/// </summary>
public sealed class FabricaDeContextoEnTiempoDeDiseno : IDesignTimeDbContextFactory<MesaPartesDbContext>
{
    public MesaPartesDbContext CreateDbContext(string[] args)
    {
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>()
            .UseNpgsql("Host=localhost;Database=diseno")
            .Options;
        return new MesaPartesDbContext(opciones, new ContextoDeDiseno(), new RelojDeDiseno());
    }

    private sealed class ContextoDeDiseno : IContextoDeInstitucion
    {
        public bool EstaFijado => true;

        public bool EsPlataforma => true;

        public Guid InstitucionId => throw new InvalidOperationException("El ámbito de plataforma no tiene institución.");
    }

    private sealed class RelojDeDiseno : IReloj
    {
        public DateTimeOffset AhoraUtc => DateTimeOffset.UnixEpoch;
    }
}
