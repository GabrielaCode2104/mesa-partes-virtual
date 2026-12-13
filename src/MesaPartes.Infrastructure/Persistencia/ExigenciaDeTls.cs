using System.Net;
using Npgsql;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>
/// TLS obligatorio hacia PostgreSQL (T450, enmienda 24, R-227). Una cadena que apunta a un servidor que no es local (Neon)
/// debe llevar <c>SSL Mode</c> igual a <c>Require</c>, <c>VerifyCA</c> o <c>VerifyFull</c> (se recomienda <c>VerifyFull</c>,
/// que además valida el certificado y el nombre del servidor). Los servidores locales (Testcontainers, Aspire) quedan fuera.
/// La composición la aplica fuera de desarrollo y el modo <c>--migrar</c> (T452), siempre. El mensaje nombra la
/// configuración y nunca muestra la cadena, el servidor ni la contraseña.
/// </summary>
public static class ExigenciaDeTls
{
    private static readonly SslMode[] ModosConTlsObligatorio = [SslMode.Require, SslMode.VerifyCA, SslMode.VerifyFull];

    /// <returns>La misma cadena, si cumple.</returns>
    /// <exception cref="InvalidOperationException">Si el servidor es remoto y la conexión no exige TLS.</exception>
    public static string Verificar(string cadena, string nombre)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cadena);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);

        var constructor = new NpgsqlConnectionStringBuilder(cadena);
        if (EsLocal(constructor.Host) || ModosConTlsObligatorio.Contains(constructor.SslMode))
        {
            return cadena;
        }

        throw new InvalidOperationException(
            $"La configuración {nombre} apunta a un servidor remoto sin TLS obligatorio; agregue SSL Mode=VerifyFull (o Require o VerifyCA). La aplicación no puede arrancar.");
    }

    /// <summary>Local si todos los servidores de la cadena son <c>localhost</c>, una dirección de bucle o un socket Unix.</summary>
    private static bool EsLocal(string? servidores)
        => !string.IsNullOrWhiteSpace(servidores)
            && servidores.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(EsServidorLocal);

    private static bool EsServidorLocal(string servidor)
    {
        if (servidor.StartsWith('/'))
        {
            return true;
        }

        // Quita el puerto si viene como «servidor:puerto» (pero no rompe «::1»).
        var sinPuerto = servidor.Count(c => c == ':') == 1 ? servidor[..servidor.IndexOf(':', StringComparison.Ordinal)] : servidor;
        return string.Equals(sinPuerto, "localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(sinPuerto.Trim('[', ']'), out var direccion) && IPAddress.IsLoopback(direccion));
    }
}
