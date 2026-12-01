using System.Globalization;
using MesaPartes.Application.Puertos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>Contraseñas de los cuatro roles de la aplicación (R-02), una distinta por rol.</summary>
/// <param name="Migrador">Rol <c>mpv_migrador</c>, dueño de las tablas.</param>
/// <param name="Aplicacion">Rol <c>mpv_app</c>, el de la API.</param>
/// <param name="Hangfire">Rol <c>mpv_hangfire</c>, el de los trabajos en segundo plano.</param>
/// <param name="Cifrado">Rol <c>mpv_cifrado</c>, el del servicio de cifrado.</param>
public sealed record ContrasenasDeLosRoles(string Migrador, string Aplicacion, string Hangfire, string Cifrado)
{
    public IEnumerable<(string Rol, string Contrasena)> Pares =>
    [
        (PreparadorDeBaseDeDatos.RolMigrador, Migrador),
        ("mpv_app", Aplicacion),
        ("mpv_hangfire", Hangfire),
        ("mpv_cifrado", Cifrado),
    ];
}

/// <summary>
/// Comando de un solo uso del desarrollo local con Aspire (T142, R-14): deja el PostgreSQL de Aspire como lo dejan T031, T038
/// y T039 en Neon. Con la cadena del superusuario de Aspire aplica <c>roles.sql</c> y asigna la contraseña de cada rol; luego
/// migra con <c>mpv_migrador</c>. Así la API se conecta siempre con su rol (<c>mpv_app</c>) y nunca como superusuario, que se
/// saltaría RLS. Es idempotente: se ejecuta en cada arranque del AppHost y vuelve a asignar las contraseñas configuradas.
/// </summary>
/// <remarks>
/// Lee la cadena del superusuario de <c>ConnectionStrings:mesapartes</c> (la inyecta Aspire a este recurso, nunca a la API)
/// y las contraseñas de <c>BaseDeDatos:ContrasenaMigrador</c>, <c>…Aplicacion</c>, <c>…Hangfire</c> y <c>…Cifrado</c>. Los mensajes
/// de error nombran la configuración y nunca su valor.
/// </remarks>
public static class PreparadorDeBaseDeDatos
{
    /// <summary>Argumento de línea de comandos que activa el comando en <c>MesaPartes.Api</c>.</summary>
    public const string Argumento = "--preparar-base-de-datos";

    /// <summary>Cadena del superusuario de Aspire (el recurso de base de datos se llama <c>mesapartes</c>).</summary>
    public const string ConfiguracionDeLaCadenaDeAdministracion = "ConnectionStrings:mesapartes";

    public const string RolMigrador = "mpv_migrador";

    /// <summary>Largo mínimo de cada contraseña; las elige la persona responsable en los User Secrets del AppHost.</summary>
    public const int LongitudMinimaDeContrasena = 16;

    private static readonly string[] Configuraciones =
    [
        "BaseDeDatos:ContrasenaMigrador",
        "BaseDeDatos:ContrasenaAplicacion",
        "BaseDeDatos:ContrasenaHangfire",
        "BaseDeDatos:ContrasenaCifrado",
    ];

    /// <returns>0 si la base quedó preparada; 1 si falta o no es válida la configuración, o si PostgreSQL rechazó algo.</returns>
    public static async Task<int> EjecutarAsync(
        IConfiguration configuracion, TextWriter salida, TextWriter error, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        ArgumentNullException.ThrowIfNull(salida);
        ArgumentNullException.ThrowIfNull(error);

        string[] secretos = [];
        try
        {
            var cadena = LeerCadenaDeAdministracion(configuracion);
            var contrasenas = LeerContrasenas(configuracion);
            secretos = [.. contrasenas.Pares.Select(par => par.Contrasena)];

            await PrepararAsync(cadena, contrasenas, cancelacion);
            salida.WriteLine("Base de datos preparada: roles aplicados, contraseñas asignadas y migraciones aplicadas con mpv_migrador.");
            return 0;
        }
        catch (InvalidOperationException excepcion)
        {
            // Configuración que falta o no es válida: el mensaje nombra la configuración, nunca su valor.
            error.WriteLine(excepcion.Message);
            return 1;
        }
        catch (Exception excepcion) when (excepcion is NpgsqlException or DbUpdateException)
        {
            error.WriteLine(Sanear($"No se pudo preparar la base de datos ({excepcion.GetType().Name}): {PrimeraLinea(excepcion.Message)}", secretos));
            return 1;
        }
    }

    /// <summary>
    /// Aplica <c>roles.sql</c> y las contraseñas con la conexión de administración y migra con <c>mpv_migrador</c>. La
    /// cadena de administración debe apuntar ya a la base de datos de la aplicación.
    /// </summary>
    public static async Task PrepararAsync(string cadenaDeAdministracion, ContrasenasDeLosRoles contrasenas, CancellationToken cancelacion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadenaDeAdministracion);
        ArgumentNullException.ThrowIfNull(contrasenas);

        var administracion = new NpgsqlConnectionStringBuilder(cadenaDeAdministracion) { Pooling = false };
        await using (var conexion = new NpgsqlConnection(administracion.ConnectionString))
        {
            await conexion.OpenAsync(cancelacion);

            await using (var roles = new NpgsqlCommand(LectorDeScripts.Leer("roles.sql"), conexion))
            {
                await roles.ExecuteNonQueryAsync(cancelacion);
            }

            foreach (var (rol, contrasena) in contrasenas.Pares)
            {
                // El servidor arma la sentencia con las comillas correctas; la contraseña no viaja concatenada por el cliente.
                string sentencia;
                await using (var armar = new NpgsqlCommand("SELECT format('ALTER ROLE %I PASSWORD %L', @rol::text, @contrasena::text)", conexion))
                {
                    armar.Parameters.AddWithValue("rol", rol);
                    armar.Parameters.AddWithValue("contrasena", contrasena);
                    sentencia = (string)(await armar.ExecuteScalarAsync(cancelacion))!;
                }

                await using var asignar = new NpgsqlCommand(sentencia, conexion);
                await asignar.ExecuteNonQueryAsync(cancelacion);
            }
        }

        var migrador = new NpgsqlConnectionStringBuilder(administracion.ConnectionString)
        {
            Username = RolMigrador,
            Password = contrasenas.Migrador,
        };
        var opciones = new DbContextOptionsBuilder<MesaPartesDbContext>().UseNpgsql(migrador.ConnectionString).Options;
        await using var contexto = new MesaPartesDbContext(opciones, new ContextoDeMigracion(), new RelojDelSistema());
        await contexto.Database.MigrateAsync(cancelacion);
    }

    /// <summary>Cadena del superusuario de Aspire; lanza <see cref="InvalidOperationException"/> si falta.</summary>
    public static string LeerCadenaDeAdministracion(IConfiguration configuracion)
    {
        var cadena = configuracion[ConfiguracionDeLaCadenaDeAdministracion];
        return string.IsNullOrWhiteSpace(cadena)
            ? throw new InvalidOperationException(
                $"Falta la configuración {ConfiguracionDeLaCadenaDeAdministracion} (la cadena del PostgreSQL de Aspire, que el AppHost inyecta al recurso migrador).")
            : cadena;
    }

    /// <summary>
    /// Las cuatro contraseñas: todas presentes, de al menos <see cref="LongitudMinimaDeContrasena"/> caracteres y distintas
    /// entre sí. Lanza <see cref="InvalidOperationException"/> nombrando la configuración, nunca el valor.
    /// </summary>
    public static ContrasenasDeLosRoles LeerContrasenas(IConfiguration configuracion)
    {
        var valores = new string[Configuraciones.Length];
        for (var i = 0; i < Configuraciones.Length; i++)
        {
            var valor = configuracion[Configuraciones[i]];
            if (string.IsNullOrWhiteSpace(valor))
            {
                throw new InvalidOperationException(
                    $"Falta la configuración {Configuraciones[i]} (parámetro secreto del AppHost, T142); el comando no puede asignar la contraseña de ese rol.");
            }

            if (valor.Length < LongitudMinimaDeContrasena)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"La configuración {Configuraciones[i]} debe tener al menos {LongitudMinimaDeContrasena} caracteres."));
            }

            valores[i] = valor;
        }

        if (valores.Distinct(StringComparer.Ordinal).Count() != valores.Length)
        {
            throw new InvalidOperationException("Cada rol necesita una contraseña distinta: hay contraseñas repetidas en BaseDeDatos:Contrasena*.");
        }

        return new ContrasenasDeLosRoles(valores[0], valores[1], valores[2], valores[3]);
    }

    private static string PrimeraLinea(string texto) => texto.Split('\n', 2)[0].Trim();

    private static string Sanear(string texto, IEnumerable<string> secretos)
        => secretos.Where(secreto => secreto.Length > 0).Aggregate(texto, (actual, secreto) => actual.Replace(secreto, "***", StringComparison.Ordinal));

    /// <summary>Contexto de plataforma sin institución: lo que necesita una migración, que no lee datos de instituciones.</summary>
    private sealed class ContextoDeMigracion : IContextoDeInstitucion
    {
        public bool EstaFijado => true;

        public bool EsPlataforma => true;

        public Guid InstitucionId => throw new InvalidOperationException("El ámbito de plataforma no tiene institución.");
    }
}
