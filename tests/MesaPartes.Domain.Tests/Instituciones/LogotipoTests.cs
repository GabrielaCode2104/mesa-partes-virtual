using System.Text;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Domain.Tests.Instituciones;

/// <summary>
/// T074 (FR-006, P024): el logotipo se identifica por la firma de bytes (nunca por la extensión ni por el tipo de contenido),
/// solo PNG, JPEG o WebP, de hasta 1 MB, con las dimensiones leídas del encabezado; sin SVG.
/// </summary>
public class LogotipoTests
{
    // ---------- formatos válidos ----------

    [Fact]
    public void Reconoce_un_PNG_por_su_firma_y_lee_las_dimensiones_de_IHDR()
    {
        var resultado = Logotipo.Validar(Imagen.Png(240, 200));

        Assert.True(resultado.EsExito);
        Assert.Equal(FormatoDeLogotipo.Png, resultado.Valor.Formato);
        Assert.Equal(240, resultado.Valor.Ancho);
        Assert.Equal(200, resultado.Valor.Alto);
        Assert.Equal("image/png", resultado.Valor.TipoDeContenido);
        Assert.Equal("png", resultado.Valor.Extension);
    }

    [Fact]
    public void Reconoce_un_JPEG_por_su_firma_y_lee_las_dimensiones_del_marcador_SOF()
    {
        var resultado = Logotipo.Validar(Imagen.Jpeg(256, 240));

        Assert.True(resultado.EsExito);
        Assert.Equal(FormatoDeLogotipo.Jpeg, resultado.Valor.Formato);
        Assert.Equal(256, resultado.Valor.Ancho);
        Assert.Equal(240, resultado.Valor.Alto);
        Assert.Equal("image/jpeg", resultado.Valor.TipoDeContenido);
        Assert.Equal("jpg", resultado.Valor.Extension);
    }

    [Fact]
    public void El_JPEG_progresivo_con_tablas_antes_del_marcador_SOF_tambien_se_lee()
    {
        var resultado = Logotipo.Validar(Imagen.Jpeg(180, 180, marcadorDeCuadro: 0xC2, conTablaHuffmanAntes: true));

        Assert.True(resultado.EsExito);
        Assert.Equal((180, 180), (resultado.Valor.Ancho, resultado.Valor.Alto));
    }

    [Theory]
    [InlineData(TipoDeWebP.ConPerdida, 128, 120)]
    [InlineData(TipoDeWebP.SinPerdida, 128, 120)]
    [InlineData(TipoDeWebP.Extendido, 128, 120)]
    public void Reconoce_un_WebP_en_sus_tres_variantes(TipoDeWebP tipo, int ancho, int alto)
    {
        var resultado = Logotipo.Validar(Imagen.WebP(tipo, ancho, alto));

        Assert.True(resultado.EsExito);
        Assert.Equal(FormatoDeLogotipo.WebP, resultado.Valor.Formato);
        Assert.Equal((ancho, alto), (resultado.Valor.Ancho, resultado.Valor.Alto));
        Assert.Equal("image/webp", resultado.Valor.TipoDeContenido);
        Assert.Equal("webp", resultado.Valor.Extension);
    }

    [Fact]
    public void Informa_el_tamano_del_archivo()
    {
        var bytes = Imagen.Png(100, 100, relleno: 500);

        Assert.Equal(bytes.Length, Logotipo.Validar(bytes).Valor.Tamano);
    }

    // ---------- lo que no se acepta ----------

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"100\"><script>alert(1)</script></svg>")]
    [InlineData("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("   <svg viewBox=\"0 0 10 10\"></svg>")]
    [InlineData("<html><body>no soy una imagen</body></html>")]
    public void Rechaza_un_SVG_y_cualquier_texto_aunque_el_nombre_diga_png(string contenido)
    {
        var resultado = Logotipo.Validar(Encoding.UTF8.GetBytes(contenido));

        Assert.True(resultado.EsFallo);
        Assert.Equal("logotipo_formato_invalido",resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
    }

    [Fact]
    public void Rechaza_formatos_de_imagen_no_permitidos_aunque_sean_imagenes_reales()
    {
        var gif = Encoding.ASCII.GetBytes("GIF89a").Concat(new byte[40]).ToArray();
        var bmp = "BM"u8.ToArray().Concat(new byte[60]).ToArray();
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7").Concat(new byte[40]).ToArray();

        foreach (var contenido in new[] { gif, bmp, pdf })
        {
            Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(contenido).Error!.Codigo);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(11)]
    public void Rechaza_un_archivo_vacio_o_demasiado_corto_para_tener_firma(int largo)
    {
        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(new byte[largo]).Error!.Codigo);
    }

    [Fact]
    public void Un_RIFF_que_no_es_WebP_se_rechaza()
    {
        var wav = Encoding.ASCII.GetBytes("RIFF").Concat(new byte[4]).Concat(Encoding.ASCII.GetBytes("WAVEfmt ")).Concat(new byte[20]).ToArray();

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(wav).Error!.Codigo);
    }

    [Fact]
    public void Un_PNG_truncado_antes_de_IHDR_se_rechaza()
    {
        var truncado = Imagen.Png(100, 100)[..20];

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(truncado).Error!.Codigo);
    }

    [Fact]
    public void Un_PNG_cuyo_primer_bloque_no_es_IHDR_se_rechaza()
    {
        var bytes = Imagen.Png(100, 100);
        Encoding.ASCII.GetBytes("IDAT").CopyTo(bytes, 12);

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(bytes).Error!.Codigo);
    }

    [Fact]
    public void Un_JPEG_sin_marcador_de_cuadro_se_rechaza()
    {
        var sinCuadro = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, 0xFF, 0xD9, 0x00, 0x00 };

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(sinCuadro).Error!.Codigo);
    }

    [Fact]
    public void Un_JPEG_con_un_segmento_de_largo_invalido_se_rechaza()
    {
        var invalido = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(invalido).Error!.Codigo);
    }

    [Fact]
    public void Un_WebP_con_un_primer_bloque_desconocido_se_rechaza()
    {
        var bytes = Imagen.WebP(TipoDeWebP.ConPerdida, 100, 100);
        Encoding.ASCII.GetBytes("ABCD").CopyTo(bytes, 12);

        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(bytes).Error!.Codigo);
    }

    // ---------- tamaño ----------

    [Fact]
    public void Acepta_un_archivo_de_exactamente_1_MB()
    {
        var bytes = Imagen.Png(100, 100, relleno: (int)Logotipo.TamanoMaximo - Imagen.Png(100, 100).Length);

        Assert.Equal(1_048_576, bytes.Length);
        Assert.True(Logotipo.Validar(bytes).EsExito);
    }

    [Fact]
    public void Rechaza_un_archivo_de_mas_de_1_MB_con_su_propio_codigo()
    {
        var bytes = Imagen.Png(100, 100, relleno: (int)Logotipo.TamanoMaximo - Imagen.Png(100, 100).Length + 1);

        var resultado = Logotipo.Validar(bytes);

        Assert.True(resultado.EsFallo);
        Assert.Equal("logotipo_demasiado_grande", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.ContenidoDemasiadoGrande, resultado.Error.Tipo);
    }

    [Fact]
    public void El_tamano_se_revisa_antes_que_el_formato()
    {
        var resultado = Logotipo.Validar(new byte[(int)Logotipo.TamanoMaximo + 1]);

        Assert.Equal("logotipo_demasiado_grande", resultado.Error!.Codigo);
    }

    // ---------- dimensiones ----------

    [Fact]
    public void Acepta_hasta_1024_por_1024()
    {
        Assert.True(Logotipo.Validar(Imagen.Png(1024, 1024)).EsExito);
    }

    [Theory]
    [InlineData(1025, 1025)]
    [InlineData(1025, 1024)]
    [InlineData(1024, 1025)]
    [InlineData(4000, 4000)]
    [InlineData(1500, 1000)] // horizontal
    [InlineData(1000, 1500)] // vertical
    public void Rechaza_dimensiones_de_mas_de_1024_con_su_propio_codigo_y_las_cifras(int ancho, int alto)
    {
        var imagen = Imagen.Png(ancho, alto);

        var resultado = Logotipo.Validar(imagen);

        Assert.True(resultado.EsFallo);
        Assert.Equal("logotipo_dimensiones_invalidas", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.Validacion, resultado.Error.Tipo);
        Assert.Equal(ancho, resultado.Error.Extensiones!["ancho"]);
        Assert.Equal(alto, resultado.Error.Extensiones["alto"]);
        Assert.Equal(imagen.Length, resultado.Error.Extensiones["tamano"]);
        Assert.Contains("1024", resultado.Error.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_imagen_de_mas_de_1024_y_alargada_se_informa_por_las_dimensiones_primero()
    {
        Assert.Equal("logotipo_dimensiones_invalidas", Logotipo.Validar(Imagen.Png(3000, 500)).Error!.Codigo);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    public void Rechaza_dimensiones_en_cero(int ancho, int alto)
    {
        Assert.Equal("logotipo_formato_invalido", Logotipo.Validar(Imagen.Png(ancho, alto)).Error!.Codigo);
    }

    [Fact]
    public void Acepta_una_proporcion_cuadrada_o_casi_cuadrada_y_rechaza_una_alargada()
    {
        Assert.True(Logotipo.Validar(Imagen.Png(100, 100)).EsExito);
        Assert.True(Logotipo.Validar(Imagen.Png(125, 100)).EsExito);
        Assert.True(Logotipo.Validar(Imagen.Png(100, 125)).EsExito);
        Assert.Equal("logotipo_proporcion_invalida", Logotipo.Validar(Imagen.Png(126, 100)).Error!.Codigo);
        Assert.Equal("logotipo_proporcion_invalida", Logotipo.Validar(Imagen.Png(100, 126)).Error!.Codigo);
        Assert.Equal("logotipo_proporcion_invalida", Logotipo.Validar(Imagen.Png(1000, 200)).Error!.Codigo);
    }

    [Theory]
    [InlineData(800, 400)] // horizontal
    [InlineData(400, 800)] // vertical
    public void La_proporcion_invalida_lleva_las_cifras_y_el_limite_en_el_mensaje(int ancho, int alto)
    {
        var imagen = Imagen.Png(ancho, alto);

        var error = Logotipo.Validar(imagen).Error!;

        Assert.Equal("logotipo_proporcion_invalida", error.Codigo);
        Assert.Equal(TipoDeError.Validacion, error.Tipo);
        Assert.Equal(ancho, error.Extensiones!["ancho"]);
        Assert.Equal(alto, error.Extensiones["alto"]);
        Assert.Equal(imagen.Length, error.Extensiones["tamano"]);
        Assert.Contains("5 a 4", error.Mensaje, StringComparison.Ordinal);
    }

    // ---------- mensajes ----------

    [Fact]
    public void Los_mensajes_de_cada_causa_estan_en_usted_con_las_cifras_y_sin_dos_puntos()
    {
        var errores = new[]
        {
            Logotipo.Validar(Encoding.UTF8.GetBytes("<svg></svg><svg></svg>")).Error!,
            Logotipo.Validar(Imagen.Png(2000, 2000)).Error!,
            Logotipo.Validar(Imagen.Png(800, 400)).Error!,
            Logotipo.Validar(new byte[(int)Logotipo.TamanoMaximo + 1]).Error!,
        };

        Assert.Equal(
            ["logotipo_formato_invalido", "logotipo_dimensiones_invalidas", "logotipo_proporcion_invalida", "logotipo_demasiado_grande"],
            errores.Select(e => e.Codigo));
        Assert.All(errores, e => Assert.DoesNotContain(':', e.Mensaje));
        Assert.Contains("PNG, JPEG o WebP", errores[0].Mensaje, StringComparison.Ordinal);
        Assert.Contains("1 MB", errores[3].Mensaje, StringComparison.Ordinal);
    }

    // ---------- apoyo: imágenes mínimas con encabezado válido ----------

    public enum TipoDeWebP
    {
        ConPerdida,
        SinPerdida,
        Extendido,
    }

    private static class Imagen
    {
        public static byte[] Png(int ancho, int alto, int relleno = 0)
        {
            var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            bytes.AddRange([0, 0, 0, 13]);
            bytes.AddRange(Encoding.ASCII.GetBytes("IHDR"));
            bytes.AddRange(UInt32DeRedondeo(ancho));
            bytes.AddRange(UInt32DeRedondeo(alto));
            bytes.AddRange([8, 6, 0, 0, 0, 0, 0, 0, 0]);
            bytes.AddRange(new byte[relleno]);
            return [.. bytes];
        }

        public static byte[] Jpeg(int ancho, int alto, byte marcadorDeCuadro = 0xC0, bool conTablaHuffmanAntes = false)
        {
            var bytes = new List<byte> { 0xFF, 0xD8 };
            bytes.AddRange([0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);
            if (conTablaHuffmanAntes)
            {
                bytes.AddRange([0xFF, 0xC4, 0x00, 0x05, 0x00, 0x00, 0x00]);
            }

            bytes.AddRange([0xFF, marcadorDeCuadro, 0x00, 0x0B, 0x08]);
            bytes.AddRange([(byte)(alto >> 8), (byte)alto, (byte)(ancho >> 8), (byte)ancho]);
            bytes.AddRange([0x01, 0x01, 0x11, 0x00, 0xFF, 0xD9]);
            return [.. bytes];
        }

        public static byte[] WebP(TipoDeWebP tipo, int ancho, int alto)
        {
            var carga = new List<byte>();
            string bloque;
            switch (tipo)
            {
                case TipoDeWebP.ConPerdida:
                    bloque = "VP8 ";
                    carga.AddRange([0x10, 0x02, 0x00, 0x9D, 0x01, 0x2A, (byte)ancho, (byte)(ancho >> 8), (byte)alto, (byte)(alto >> 8)]);
                    break;
                case TipoDeWebP.SinPerdida:
                    bloque = "VP8L";
                    var empaquetado = (uint)(ancho - 1) | ((uint)(alto - 1) << 14);
                    carga.Add(0x2F);
                    carga.AddRange(BitConverter.GetBytes(empaquetado));
                    break;
                default:
                    bloque = "VP8X";
                    carga.AddRange([0x00, 0x00, 0x00, 0x00]);
                    carga.AddRange([(byte)(ancho - 1), (byte)((ancho - 1) >> 8), (byte)((ancho - 1) >> 16)]);
                    carga.AddRange([(byte)(alto - 1), (byte)((alto - 1) >> 8), (byte)((alto - 1) >> 16)]);
                    break;
            }

            var cuerpo = new List<byte>();
            cuerpo.AddRange(Encoding.ASCII.GetBytes("WEBP"));
            cuerpo.AddRange(Encoding.ASCII.GetBytes(bloque));
            cuerpo.AddRange(BitConverter.GetBytes((uint)carga.Count));
            cuerpo.AddRange(carga);

            var bytes = new List<byte>();
            bytes.AddRange(Encoding.ASCII.GetBytes("RIFF"));
            bytes.AddRange(BitConverter.GetBytes((uint)cuerpo.Count));
            bytes.AddRange(cuerpo);
            return [.. bytes];
        }

        private static byte[] UInt32DeRedondeo(int valor) => [(byte)(valor >> 24), (byte)(valor >> 16), (byte)(valor >> 8), (byte)valor];
    }
}
