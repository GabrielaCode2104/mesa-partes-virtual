using System.Net;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Almacenamiento;

namespace MesaPartes.Api.IntegrationTests.Nube;

/// <summary>
/// T081 (R-09): el adaptador contra Cloudflare R2 real, de la categoría <c>Cloud</c>. Se ejecuta a mano
/// (<c>--filter-trait "Categoria=Cloud"</c>) y se omite sola si no existen las claves <c>R2:*</c> de
/// <see cref="ConfiguracionDeNube"/> (el CI no las tiene, y aún no hay cuenta: T088). Usa una institución inventada, así que sus
/// objetos no se mezclan con los de ninguna institución real, y los borra al terminar.
/// </summary>
[Trait("Categoria", "Cloud")]
public sealed class R2Tests
{
    [FactDeR2]
    public async Task Guardar_leer_y_eliminar_un_logotipo_en_R2()
    {
        var cancelacion = TestContext.Current.CancellationToken;
        using var cliente = AlmacenDeLogotipos.CrearClienteS3(
            ConfiguracionDeNube.R2Endpoint, ConfiguracionDeNube.R2ClaveDeAcceso, ConfiguracionDeNube.R2ClaveSecreta);
        var almacen = new AlmacenDeLogotipos(cliente, ConfiguracionDeNube.R2Bucket, "mesadepartesvirtual.win", new SinProgramacion());
        var institucion = Guid.CreateVersion7();
        var png = ApoyoDeNube.Png(64, 64);

        var guardado = await almacen.GuardarAsync(institucion, png, cancelacion);

        Assert.True(guardado.EsExito, guardado.Error?.Codigo);
        try
        {
            var objeto = await cliente.GetObjectAsync(ConfiguracionDeNube.R2Bucket, guardado.Valor.Clave, cancelacion);
            Assert.Equal(HttpStatusCode.OK, objeto.HttpStatusCode);
            Assert.Equal("image/png", objeto.Headers.ContentType);
            Assert.Equal("public, max-age=31536000, immutable", objeto.Headers.CacheControl);
            using var memoria = new MemoryStream();
            await objeto.ResponseStream.CopyToAsync(memoria, cancelacion);
            Assert.Equal(png, memoria.ToArray());
        }
        finally
        {
            await almacen.EliminarAsync(guardado.Valor.Clave, cancelacion);
        }

        await Assert.ThrowsAsync<Amazon.S3.AmazonS3Exception>(
            () => cliente.GetObjectAsync(ConfiguracionDeNube.R2Bucket, guardado.Valor.Clave, cancelacion));
    }

    [FactDeR2]
    public async Task Un_contenido_invalido_no_llega_a_R2()
    {
        using var cliente = AlmacenDeLogotipos.CrearClienteS3(
            ConfiguracionDeNube.R2Endpoint, ConfiguracionDeNube.R2ClaveDeAcceso, ConfiguracionDeNube.R2ClaveSecreta);
        var almacen = new AlmacenDeLogotipos(cliente, ConfiguracionDeNube.R2Bucket, "mesadepartesvirtual.win", new SinProgramacion());

        var resultado = await almacen.GuardarAsync(Guid.CreateVersion7(), "<svg/>"u8.ToArray(), TestContext.Current.CancellationToken);

        Assert.Equal("logotipo_formato_invalido", resultado.Error!.Codigo);
    }

    private sealed class SinProgramacion : IProgramadorDeLimpiezaDeLogotipos
    {
        public void Programar(string clave, TimeSpan espera)
        {
        }
    }
}

/// <summary>PNG mínimo con encabezado válido para las pruebas de nube.</summary>
internal static class ApoyoDeNube
{
    public static byte[] Png(int ancho, int alto)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
        bytes.AddRange([(byte)(ancho >> 24), (byte)(ancho >> 16), (byte)(ancho >> 8), (byte)ancho]);
        bytes.AddRange([(byte)(alto >> 24), (byte)(alto >> 16), (byte)(alto >> 8), (byte)alto]);
        bytes.AddRange([8, 6, 0, 0, 0, 0, 0, 0, 0]);
        return [.. bytes];
    }
}
