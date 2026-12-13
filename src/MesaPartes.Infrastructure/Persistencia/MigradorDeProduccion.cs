using MesaPartes.Application.Puertos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// Modo de un solo uso <c>--migrar</c> (T452, enmienda 24, R-227): aplica las migraciones pendientes en la base de producción
/// (Neon) desde el equipo de la persona responsable, antes de desplegar. La API nunca migra al arrancar (R-14). Solo usa el
/// rol <c>mpv_migrador</c>, dueño de las tablas, con TLS obligatorio si el servidor no es local (T450). A diferencia de
/// <see cref="PreparadorDeBaseDeDatos"/> no aplica <c>roles.sql</c> ni asigna contraseñas: en Neon eso lo hacen el
/// propietario y <c>tools/neon/Asignar-ContrasenasDeRoles.ps1</c> (T039).
/// </summary>
public static class MigradorDeProduccion
{
    /// <summary>Argumento de línea de comandos que activa el modo en <c>MesaPartes.Api</c>.</summary>
    public const string Argumento = "--migrar";

    public const string ConfiguracionDeLaCadena = "ConnectionStrings:Migrador";

    /// <returns>0 si la base quedó al día; 1 si falta o no es válida la configuración, o si PostgreSQL rechazó algo.</returns>
    public static async Task<int> EjecutarAsync(
        IConfiguration configuracion, TextWriter salida, TextWriter error, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(error);

        string? contrasena = null;
        try
        {
            var cadena = LeerCadena(configuracion);
            contrasena = new NpgsqlConnectionStringBuilder(cadena).Password;

            var aplicadas = await MigrarAsync(cadena, cancelacion);
            salida.WriteLine(aplicadas.Count == 0
                ? "La base ya estaba al día: no hay migraciones pendientes."
                : $"{aplicadas.Count} migraciones aplicadas con mpv_migrador: {string.Join(", ", aplicadas)}.");
            return 0;
        }
        catch (InvalidOperationException excepcion)
        {
            // Configuración que falta o no es válida: el mensaje nombra la configuración, nunca su valor.
            error.WriteLine(Sanear(excepcion.Message, contrasena));
            return 1;
        }
        catch (Exception excepcion) when (excepcion is NpgsqlException or DbUpdateException)
        {
            error.WriteLine(Sanear($"No se pudo migrar la base de datos ({excepcion.GetType().Name}): {PrimeraLinea(excepcion.Message)}", contrasena));
            return 1;
        }
    }

    /// <summary>
    /// La cadena de <see cref="ConfiguracionDeLaCadena"/>: presente, con el usuario <c>mpv_migrador</c> y con TLS obligatorio si
    /// el servidor no es local. Lanza <see cref="InvalidOperationException"/> nombrando la configuración, nunca su valor.
    /// </summary>
    public static string LeerCadena(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);

        var cadena = configuracion[ConfiguracionDeLaCadena];
        if (string.IsNullOrWhiteSpace(cadena))
        {
            throw new InvalidOperationException(
                $"Falta la configuración {ConfiguracionDeLaCadena} (cadena directa de Neon con el rol mpv_migrador); el comando no puede migrar.");
        }

        if (!string.Equals(new NpgsqlConnectionStringBuilder(cadena).Username, PreparadorDeBaseDeDatos.RolMigrador, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"La configuración {ConfiguracionDeLaCadena} debe usar el rol {PreparadorDeBaseDeDatos.RolMigrador}, dueño de las tablas; ningún otro rol migra.");
        }

        return ExigenciaDeTls.Verificar(cadena, ConfiguracionDeLaCadena);
    }

    /// <returns>Los nombres de las migraciones que se aplicaron (vacío si la base ya estaba al día).</returns>
    public static async Task<IReadOnlyList<string>> MigrarAsync(string cadena, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadena);

        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>().UseNpgsql(cadena).Options;
        await using var contexto = new MesaPartesDbContext(opciones, new ContextoDeMigracion(), new RelojDelSistema());
        var pendientes = (await contexto.Database.GetPendingMigrationsAsync(cancelacion)).ToList();
        if (pendientes.Count > 0)
        {
            await contexto.Database.MigrateAsync(cancelacion);
        }

        return pendientes;
    }

    private static string PrimeraLinea(string texto) => texto.Split('\n', 2)[0].Trim();

    private static string Sanear(string texto, string? contrasena)
        => string.IsNullOrEmpty(contrasena) ? texto : texto.Replace(contrasena, "***", StringComparison.Ordinal);

    /// <summary>Contexto de plataforma sin institución: lo que necesita una migración, que no lee datos de instituciones.</summary>
    private sealed class ContextoDeMigracion : IContextoDeInstitucion
    {
        public bool EstaFijado => true;

        public bool EsPlataforma => true;

        public Guid InstitucionId => throw new InvalidOperationException("El ámbito de plataforma no tiene institución.");
    }
}
