using System.Net;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>
/// T081 (R-09): el adaptador de R2 cumple el contrato con el SDK de S3 real, pero sin nube: detrás del cliente hay un servidor
/// S3 en memoria (un manejador HTTP que atiende <c>PUT</c>, <c>GET</c> y <c>DELETE</c> con rutas de estilo de ruta, como R2).
/// Las pruebas contra el R2 real están en <c>Nube/R2Tests</c> y se omiten solas sin credenciales.
/// </summary>
public sealed class AlmacenDeLogotiposR2Tests : ContratoDeAlmacenDeLogotipos
{
    private const string Bucket = "mpv-logotipos";

    protected override IEscenarioDeAlmacen Crear() => new EscenarioR2();

    [Fact]
    public async Task Las_peticiones_van_al_bucket_con_ruta_de_estilo_de_ruta_y_firma_de_AWS()
    {
        await using var escenario = new EscenarioR2();
        var guardado = await escenario.Almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Png(100, 100), TestContext.Current.CancellationToken);

        var put = Assert.Single(escenario.Servidor.Peticiones, p => p.Metodo == HttpMethod.Put);
        Assert.Equal($"/{Bucket}/{guardado.Valor.Clave}", put.Ruta);
        Assert.Equal("cuenta.r2.test", put.Anfitrion);
        Assert.StartsWith("AWS4-HMAC-SHA256 Credential=clave-de-prueba/", put.Autorizacion, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_tipo_de_contenido_lo_fija_el_servidor_aunque_el_archivo_diga_otra_cosa()
    {
        await using var escenario = new EscenarioR2();

        // Un JPEG verdadero: el tipo guardado es image/jpeg, sin importar nombre ni tipo declarados por quien lo sube.
        var guardado = await escenario.Almacen.GuardarAsync(Guid.CreateVersion7(), Imagenes.Jpeg(100, 100), TestContext.Current.CancellationToken);

        Assert.Equal("image/jpeg", (await escenario.LeerAsync(guardado.Valor.Clave))!.TipoDeContenido);
    }

    [Fact]
    public void Una_configuracion_incompleta_lanza_una_excepcion()
    {
        Assert.Throws<ArgumentException>(() => AlmacenDeLogotipos.CrearClienteS3("", "id", "secreto"));
        Assert.Throws<ArgumentException>(() => AlmacenDeLogotipos.CrearClienteS3("https://cuenta.r2.test", "", "secreto"));
        Assert.Throws<ArgumentException>(() => AlmacenDeLogotipos.CrearClienteS3("https://cuenta.r2.test", "id", " "));
        Assert.Throws<ArgumentException>(() => AlmacenDeLogotipos.CrearClienteS3("no-es-una-url", "id", "secreto"));
    }

    private sealed class EscenarioR2 : IEscenarioDeAlmacen
    {
        private readonly ProgramadorGrabador _programador = new();
        private readonly AmazonS3Client _cliente;

        public EscenarioR2()
        {
            _cliente = AlmacenDeLogotipos.CrearClienteS3(
                "https://cuenta.r2.test", "clave-de-prueba", "secreto-de-prueba-que-no-es-real", new FabricaDeServidor(Servidor));
            Almacen = new AlmacenDeLogotipos(_cliente, Bucket, Dominio, _programador);
        }

        public ServidorS3EnMemoria Servidor { get; } = new(Bucket);

        public IAlmacenDeLogotipos Almacen { get; }

        public int ObjetosGuardados => Servidor.Objetos.Count;

        public IReadOnlyList<(string Clave, TimeSpan Espera)> EliminacionesProgramadas => _programador.Programadas;

        public Task<ObjetoGuardado?> LeerAsync(string clave)
            => Task.FromResult(Servidor.Objetos.TryGetValue(clave, out var objeto)
                ? new ObjetoGuardado(objeto.Contenido, objeto.TipoDeContenido, objeto.ControlDeCache)
                : null);

        public ValueTask DisposeAsync()
        {
            _cliente.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ProgramadorGrabador : IProgramadorDeLimpiezaDeLogotipos
    {
        public List<(string Clave, TimeSpan Espera)> Programadas { get; } = [];

        public void Programar(string clave, TimeSpan espera) => Programadas.Add((clave, espera));
    }

    private sealed class FabricaDeServidor(ServidorS3EnMemoria servidor) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(servidor);
    }

    public sealed record PeticionRecibida(HttpMethod Metodo, string Ruta, string Anfitrion, string Autorizacion);

    public sealed record ObjetoS3(byte[] Contenido, string TipoDeContenido, string? ControlDeCache);

    /// <summary>Servidor S3 mínimo en memoria: guarda, devuelve y borra objetos por <c>/{bucket}/{clave}</c>.</summary>
    public sealed class ServidorS3EnMemoria(string bucket) : HttpMessageHandler
    {
        public Dictionary<string, ObjetoS3> Objetos { get; } = [];

        public List<PeticionRecibida> Peticiones { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var ruta = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath);
            Peticiones.Add(new PeticionRecibida(
                request.Method, ruta, request.RequestUri.Host,
                request.Headers.TryGetValues("Authorization", out var firma) ? firma.FirstOrDefault() ?? string.Empty : string.Empty));
            var prefijo = $"/{bucket}/";
            if (!ruta.StartsWith(prefijo, StringComparison.Ordinal))
            {
                return Respuesta(HttpStatusCode.NotFound, "NoSuchBucket");
            }

            var clave = ruta[prefijo.Length..];
            if (request.Method == HttpMethod.Put)
            {
                var contenido = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                if (request.Content.Headers.ContentEncoding.Contains("aws-chunked"))
                {
                    contenido = DecodificarPorBloques(contenido);
                }

                var control = request.Headers.CacheControl?.ToString()
                    ?? (request.Content.Headers.TryGetValues("Cache-Control", out var valores) ? valores.FirstOrDefault() : null);
                Objetos[clave] = new ObjetoS3(contenido, request.Content.Headers.ContentType?.MediaType ?? string.Empty, control);
                var ok = new HttpResponseMessage(HttpStatusCode.OK);
                ok.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"0123456789abcdef\"");
                return ok;
            }

            if (request.Method == HttpMethod.Delete)
            {
                Objetos.Remove(clave);
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Get && Objetos.TryGetValue(clave, out var guardado))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(guardado.Contenido) };
            }

            return Respuesta(HttpStatusCode.NotFound, "NoSuchKey");
        }

        private static HttpResponseMessage Respuesta(HttpStatusCode estado, string codigo)
            => new(estado)
            {
                Content = new StringContent(
                    $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Error><Code>{codigo}</Code><Message>{codigo}</Message></Error>",
                    Encoding.UTF8, "application/xml"),
            };

        /// <summary>Quita el encuadre <c>aws-chunked</c> (<c>tamaño-hexadecimal;firma\r\ndatos\r\n</c>) si el SDK lo usa.</summary>
        private static byte[] DecodificarPorBloques(byte[] datos)
        {
            using var salida = new MemoryStream();
            var posicion = 0;
            while (posicion < datos.Length)
            {
                var fin = Array.IndexOf(datos, (byte)'\r', posicion);
                if (fin < 0)
                {
                    break;
                }

                var encabezado = Encoding.ASCII.GetString(datos, posicion, fin - posicion);
                var tamano = Convert.ToInt32(encabezado.Split(';')[0], 16);
                posicion = fin + 2;
                if (tamano == 0)
                {
                    break;
                }

                salida.Write(datos, posicion, tamano);
                posicion += tamano + 2;
            }

            return salida.ToArray();
        }
    }
}
