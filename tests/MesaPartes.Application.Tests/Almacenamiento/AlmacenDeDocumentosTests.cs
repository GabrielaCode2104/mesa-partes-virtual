using System.Net;
using System.Security.Cryptography;
using System.Text;
using Amazon.Runtime;
using MesaPartes.Application.Puertos;
using MesaPartes.Application.Tests.Cifrado;
using MesaPartes.Infrastructure.Almacenamiento;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>
/// T250 (FR-214, R-205): el almacén de documentos cifra con AES-256-GCM y los datos asociados <c>institucion|adjuntos|contenido|id</c>
/// antes de guardar en memoria, en la carpeta local de desarrollo o en R2 (con un servidor S3 en memoria). Fallan hasta que T250
/// cree los almacenes y los métodos de bytes del protector.
/// </summary>
public sealed class AlmacenDeDocumentosTests : IDisposable
{
    private static readonly Guid Institucion = Guid.CreateVersion7();
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7 solicitud de Rosa Quispe");

    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "mpv-documentos-" + Guid.NewGuid().ToString("N"));
    private readonly ProtectorDeDatos _protector = new(new ProveedorDeClavesDePrueba(), ContextoDePrueba.DeInstitucion(Institucion));
    private readonly AlmacenDeLogotiposR2Tests.ServidorS3EnMemoria _servidor = new("mpv-documentos");

    public void Dispose()
    {
        if (Directory.Exists(_carpeta))
        {
            Directory.Delete(_carpeta, recursive: true);
        }
    }

    private static string Clave(Guid adjunto) => $"instituciones/{Institucion:D}/borradores/{Guid.CreateVersion7():D}/{adjunto:D}";

    public static TheoryData<string> Tipos => ["memoria", "local", "r2"];

    private (IAlmacenDeDocumentos Almacen, Func<string, byte[]?> Crudo) Crear(string tipo)
    {
        IAlmacenDeObjetos objetos = tipo switch
        {
            "memoria" => new AlmacenDeDocumentosEnMemoria(),
            "local" => new AlmacenDeDocumentosLocal(_carpeta),
            _ => new AlmacenDeDocumentosR2(
                AlmacenDeLogotipos.CrearClienteS3("https://cuenta.r2.test", "clave-de-prueba", "secreto-de-prueba-que-no-es-real", new Fabrica(_servidor)),
                "mpv-documentos"),
        };
        Func<string, byte[]?> crudo = tipo switch
        {
            "memoria" => clave => ((AlmacenDeDocumentosEnMemoria)objetos).Objetos.GetValueOrDefault(clave),
            "local" => clave => File.Exists(Path.Combine(_carpeta, clave)) ? File.ReadAllBytes(Path.Combine(_carpeta, clave)) : null,
            _ => clave => _servidor.Objetos.TryGetValue(clave, out var objeto) ? objeto.Contenido : null,
        };
        return (new AlmacenDeDocumentosCifrado(objetos, _protector), crudo);
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public async Task Guarda_cifrado_y_lee_el_contenido_original(string tipo)
    {
        var (almacen, crudo) = Crear(tipo);
        var adjunto = Guid.CreateVersion7();
        var clave = Clave(adjunto);

        await almacen.GuardarAsync(Institucion, adjunto, clave, Pdf, TestContext.Current.CancellationToken);

        var guardado = crudo(clave)!;
        Assert.Equal(-1, guardado.AsSpan().IndexOf("%PDF"u8));
        Assert.Equal(-1, guardado.AsSpan().IndexOf("Rosa"u8));
        Assert.Equal(Pdf, _protector.DescifrarBytes(guardado, "adjuntos", "contenido", adjunto));
        Assert.Equal(Pdf, await almacen.LeerAsync(Institucion, adjunto, clave, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public async Task Un_objeto_leido_con_otro_identificador_no_se_descifra(string tipo)
    {
        var (almacen, _) = Crear(tipo);
        var adjunto = Guid.CreateVersion7();
        var clave = Clave(adjunto);
        await almacen.GuardarAsync(Institucion, adjunto, clave, Pdf, TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<CryptographicException>(
            () => almacen.LeerAsync(Institucion, Guid.CreateVersion7(), clave, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public async Task Leer_uno_inexistente_es_nulo_y_eliminar_lo_borra_sin_fallar_si_no_existe(string tipo)
    {
        var (almacen, crudo) = Crear(tipo);
        var adjunto = Guid.CreateVersion7();
        var clave = Clave(adjunto);
        await almacen.GuardarAsync(Institucion, adjunto, clave, Pdf, TestContext.Current.CancellationToken);

        await almacen.EliminarAsync(clave, TestContext.Current.CancellationToken);
        await almacen.EliminarAsync(clave, TestContext.Current.CancellationToken);

        Assert.Null(crudo(clave));
        Assert.Null(await almacen.LeerAsync(Institucion, adjunto, clave, TestContext.Current.CancellationToken));
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public async Task Solo_acepta_claves_de_documentos_y_nunca_rutas_arbitrarias(string tipo)
    {
        var (almacen, _) = Crear(tipo);

        await Assert.ThrowsAsync<ArgumentException>(() => almacen.GuardarAsync(
            Institucion, Guid.CreateVersion7(), "../../etc/passwd", Pdf, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentException>(() => almacen.GuardarAsync(
            Institucion, Guid.CreateVersion7(), $"instituciones/{Institucion:D}/logotipo/x.png", Pdf, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task En_R2_el_objeto_va_al_bucket_privado_sin_tipo_de_contenido_del_documento()
    {
        var (almacen, _) = Crear("r2");
        var adjunto = Guid.CreateVersion7();
        var clave = Clave(adjunto);

        await almacen.GuardarAsync(Institucion, adjunto, clave, Pdf, TestContext.Current.CancellationToken);

        var put = Assert.Single(_servidor.Peticiones, p => p.Metodo == HttpMethod.Put);
        Assert.Equal($"/mpv-documentos/{clave}", put.Ruta);
        Assert.Equal("application/octet-stream", _servidor.Objetos[clave].TipoDeContenido);
        Assert.Null(_servidor.Objetos[clave].ControlDeCache);
    }

    private sealed class Fabrica(HttpMessageHandler servidor) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(servidor);
    }
}
