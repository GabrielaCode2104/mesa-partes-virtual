using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Infrastructure.Almacenamiento;

/// <summary>Programa la eliminación diferida de un logotipo anterior (en producción, un trabajo de Hangfire).</summary>
public interface IProgramadorDeLimpiezaDeLogotipos
{
    void Programar(string clave, TimeSpan espera);
}

/// <summary>Logotipo ya validado y con su clave calculada; lo comparten el adaptador de R2 y el falso.</summary>
internal sealed record LogotipoPreparado(InformacionDeLogotipo Informacion, string Clave)
{
    public LogotipoGuardado ALogotipoGuardado() => new(Clave, Informacion.TipoDeContenido, Informacion.Ancho, Informacion.Alto);

    /// <summary>Valida el contenido (<see cref="Logotipo"/>) y calcula su clave por hash; no guarda nada.</summary>
    public static Resultado<LogotipoPreparado> Preparar(Guid institucionId, ReadOnlySpan<byte> contenido)
    {
        var validado = Logotipo.Validar(contenido);
        return validado.EsFallo
            ? Resultado.Fallo<LogotipoPreparado>(validado.Error!)
            : Resultado.Exito(new LogotipoPreparado(validado.Valor, ClavesDeLogotipo.DeContenido(institucionId, contenido, validado.Valor)));
    }

    /// <summary>Una clave que no es de un logotipo nunca se elimina: protege el resto del bucket.</summary>
    public static void ExigirClave(string? clave)
    {
        if (!ClavesDeLogotipo.EsValida(clave))
        {
            throw new ArgumentException("La clave no es la de un logotipo.", nameof(clave));
        }
    }
}

/// <summary>
/// Adaptador de <see cref="IAlmacenDeLogotipos"/> para Cloudflare R2 por la API compatible con S3 (T081, R-09, FR-006). Valida el
/// contenido por firma de bytes antes de enviar nada, guarda con una clave por hash del contenido y fija el <c>Content-Type</c> según
/// el formato detectado y un <c>Cache-Control</c> inmutable. El bucket es privado: el dominio <c>static</c> lo sirve en solo lectura.
/// Las credenciales llegan por configuración (User Secrets o Key Vault), nunca del código.
/// </summary>
public sealed class AlmacenDeLogotipos(
    IAmazonS3 cliente, string bucket, string dominioBase, IProgramadorDeLimpiezaDeLogotipos programador) : IAlmacenDeLogotipos
{
    /// <summary>
    /// Crea el cliente S3 para R2: dirección con ruta (<c>endpoint/bucket/clave</c>), región <c>auto</c> y sumas de comprobación solo
    /// cuando el servicio las exige (R2 no admite las que el SDK 4 agrega por defecto). <paramref name="fabricaHttp"/> permite
    /// sustituir el transporte en las pruebas.
    /// </summary>
    public static AmazonS3Client CrearClienteS3(
        string endpoint, string claveDeAcceso, string claveSecreta, HttpClientFactory? fabricaHttp = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(claveDeAcceso);
        ArgumentException.ThrowIfNullOrWhiteSpace(claveSecreta);
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var direccion) || direccion.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("El endpoint de R2 debe ser una URL https.", nameof(endpoint));
        }

        var configuracion = new AmazonS3Config
        {
            ServiceURL = direccion.GetLeftPart(UriPartial.Authority),
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };
        if (fabricaHttp is not null)
        {
            configuracion.HttpClientFactory = fabricaHttp;
        }

        return new AmazonS3Client(new BasicAWSCredentials(claveDeAcceso, claveSecreta), configuracion);
    }

    public async Task<Resultado<LogotipoGuardado>> GuardarAsync(
        Guid institucionId, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion)
    {
        var preparado = LogotipoPreparado.Preparar(institucionId, contenido.Span);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<LogotipoGuardado>(preparado.Error!);
        }

        using var flujo = new MemoryStream(contenido.ToArray(), writable: false);
        var peticion = new PutObjectRequest
        {
            BucketName = bucket,
            Key = preparado.Valor.Clave,
            InputStream = flujo,
            ContentType = preparado.Valor.Informacion.TipoDeContenido, // lo fija el servidor, nunca quien sube el archivo
            DisablePayloadSigning = true,
        };
        peticion.Headers.CacheControl = ClavesDeLogotipo.ControlDeCache;
        await cliente.PutObjectAsync(peticion, cancelacion);
        return Resultado.Exito(preparado.Valor.ALogotipoGuardado());
    }

    public async Task EliminarAsync(string clave, CancellationToken cancelacion)
    {
        LogotipoPreparado.ExigirClave(clave);
        // S3 y R2 responden 204 aunque el objeto no exista: eliminar uno inexistente no falla.
        await cliente.DeleteObjectAsync(bucket, clave, cancelacion);
    }

    public void ProgramarEliminacion(string clave, TimeSpan espera)
    {
        LogotipoPreparado.ExigirClave(clave);
        programador.Programar(clave, espera);
    }

    public string UrlPublica(string clave) => ClavesDeLogotipo.UrlPublica(dominioBase, clave);
}
