using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using MesaPartes.Application.Puertos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MesaPartes.Infrastructure.Almacenamiento;

/// <summary>Objetos ya cifrados: dónde se guardan (memoria, carpeta local o R2). No sabe nada del cifrado.</summary>
public interface IAlmacenDeObjetos
{
    Task GuardarAsync(string clave, byte[] sobre, CancellationToken cancelacion);

    Task<byte[]?> LeerAsync(string clave, CancellationToken cancelacion);

    Task EliminarAsync(string clave, CancellationToken cancelacion);
}

/// <summary>
/// <see cref="IAlmacenDeDocumentos"/> (T250, FR-214, R-205): cifra con <see cref="IProtectorDeDatos"/> (AES-256-GCM, clave de la
/// institución del contexto y datos asociados <c>institucion|adjuntos|contenido|id</c>) y delega el sobre a un
/// <see cref="IAlmacenDeObjetos"/>. Solo acepta claves de documentos, nunca una ruta arbitraria.
/// </summary>
public sealed partial class AlmacenDeDocumentosCifrado(IAlmacenDeObjetos objetos, IProtectorDeDatos protector) : IAlmacenDeDocumentos
{
    public const string Tabla = "adjuntos";
    public const string Columna = "contenido";

    public Task GuardarAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion)
    {
        ExigirClave(claveObjeto);
        return objetos.GuardarAsync(claveObjeto, protector.CifrarBytes(contenido.Span, Tabla, Columna, adjuntoId), cancelacion);
    }

    public async Task<byte[]?> LeerAsync(Guid institucionId, Guid adjuntoId, string claveObjeto, CancellationToken cancelacion)
    {
        ExigirClave(claveObjeto);
        var sobre = await objetos.LeerAsync(claveObjeto, cancelacion);
        return sobre is null ? null : protector.DescifrarBytes(sobre, Tabla, Columna, adjuntoId);
    }

    public Task EliminarAsync(string claveObjeto, CancellationToken cancelacion)
    {
        ExigirClave(claveObjeto);
        return objetos.EliminarAsync(claveObjeto, cancelacion);
    }

    /// <summary>Clave <c>instituciones/{institucion}/(borradores|expedientes)/{id}/{adjunto}</c>, sin datos personales.</summary>
    public static bool EsClaveValida(string? clave) => clave is not null && FormatoDeClave().IsMatch(clave);

    private static void ExigirClave(string claveObjeto)
    {
        if (!EsClaveValida(claveObjeto))
        {
            throw new ArgumentException("La clave no es la de un documento adjunto.", nameof(claveObjeto));
        }
    }

    [GeneratedRegex("^instituciones/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/(borradores|expedientes)/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    private static partial Regex FormatoDeClave();
}

/// <summary>Objetos en memoria, para las pruebas (T250). Guarda los sobres cifrados tal como llegan.</summary>
public sealed class AlmacenDeDocumentosEnMemoria : IAlmacenDeObjetos
{
    private readonly ConcurrentDictionary<string, byte[]> _objetos = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, byte[]> Objetos => _objetos;

    public Task GuardarAsync(string clave, byte[] sobre, CancellationToken cancelacion)
    {
        _objetos[clave] = sobre;
        return Task.CompletedTask;
    }

    public Task<byte[]?> LeerAsync(string clave, CancellationToken cancelacion) => Task.FromResult(_objetos.GetValueOrDefault(clave));

    public Task EliminarAsync(string clave, CancellationToken cancelacion)
    {
        _objetos.TryRemove(clave, out _);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Objetos en una carpeta local ignorada por git (T250; por defecto <c>.dev-datos/documentos</c>): es el almacén del desarrollo y
/// de los recorridos, y sobrevive a los reinicios del AppHost. Los archivos son sobres cifrados.
/// </summary>
public sealed class AlmacenDeDocumentosLocal(string carpeta) : IAlmacenDeObjetos
{
    public async Task GuardarAsync(string clave, byte[] sobre, CancellationToken cancelacion)
    {
        var ruta = Ruta(clave);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        await File.WriteAllBytesAsync(ruta, sobre, cancelacion);
    }

    public async Task<byte[]?> LeerAsync(string clave, CancellationToken cancelacion)
    {
        var ruta = Ruta(clave);
        return File.Exists(ruta) ? await File.ReadAllBytesAsync(ruta, cancelacion) : null;
    }

    public Task EliminarAsync(string clave, CancellationToken cancelacion)
    {
        File.Delete(Ruta(clave)); // no falla si no existe
        return Task.CompletedTask;
    }

    /// <summary>La clave ya viene validada; además se comprueba que la ruta final quede dentro de la carpeta.</summary>
    private string Ruta(string clave)
    {
        var raiz = Path.GetFullPath(carpeta);
        var ruta = Path.GetFullPath(Path.Combine(raiz, clave));
        return ruta.StartsWith(raiz + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? ruta
            : throw new ArgumentException("La clave sale de la carpeta de documentos.", nameof(clave));
    }
}

/// <summary>
/// Objetos en Cloudflare R2 por la API compatible con S3 (T250): bucket privado, sin URL firmadas ni acceso público; el contenido
/// es un sobre cifrado, así que se guarda como <c>application/octet-stream</c>.
/// </summary>
public sealed partial class AlmacenDeDocumentosR2(IAmazonS3 cliente, string bucket, ILogger<AlmacenDeDocumentosR2>? registro = null) : IAlmacenDeObjetos
{
    private readonly ILogger<AlmacenDeDocumentosR2> _registro = registro ?? NullLogger<AlmacenDeDocumentosR2>.Instance;

    public async Task GuardarAsync(string clave, byte[] sobre, CancellationToken cancelacion)
    {
        using var flujo = new MemoryStream(sobre, writable: false);
        try
        {
            await cliente.PutObjectAsync(
                new PutObjectRequest { BucketName = bucket, Key = clave, InputStream = flujo, ContentType = "application/octet-stream", DisablePayloadSigning = true },
                cancelacion);
        }
        catch (AmazonS3Exception e)
        {
            throw NoDisponible("guardar", e);
        }
    }

    public async Task<byte[]?> LeerAsync(string clave, CancellationToken cancelacion)
    {
        try
        {
            using var respuesta = await cliente.GetObjectAsync(bucket, clave, cancelacion);
            using var copia = new MemoryStream();
            await respuesta.ResponseStream.CopyToAsync(copia, cancelacion);
            return copia.ToArray();
        }
        catch (AmazonS3Exception e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        catch (AmazonS3Exception e)
        {
            throw NoDisponible("leer", e);
        }
    }

    public async Task EliminarAsync(string clave, CancellationToken cancelacion)
    {
        try
        {
            await cliente.DeleteObjectAsync(bucket, clave, cancelacion);
        }
        catch (AmazonS3Exception e)
        {
            throw NoDisponible("eliminar", e);
        }
    }

    /// <summary>Registra solo el estado, el código del error y el bucket; la excepción original no se adjunta ni se conserva.</summary>
    private AlmacenamientoNoDisponibleException NoDisponible(string operacion, AmazonS3Exception e)
    {
        AvisarFallo(operacion, (int)e.StatusCode, e.ErrorCode ?? "sin_codigo", bucket);
        return new AlmacenamientoNoDisponibleException();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Falló la operación {Operacion} en el almacenamiento de documentos (estado {StatusCode}, código {ErrorCode}, bucket {Bucket}).")]
    private partial void AvisarFallo(string operacion, int statusCode, string errorCode, string bucket);
}
