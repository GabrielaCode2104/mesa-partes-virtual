using System.Security.Cryptography;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Documentos;

namespace MesaPartes.Domain.Tests.Documentos;

/// <summary>
/// T237 (FR-209, FR-214, R-205; data-model.md <c>adjuntos.*</c>): reglas de los documentos que adjunta el administrado. El
/// formato se decide por la firma de bytes, nunca por la extensión ni por el tipo declarado; hay límites de 5 MB por archivo y de
/// 10 archivos y 20 MB por expediente, y la huella es el SHA-256 del contenido en claro. Fallan hasta que T247 cree
/// <see cref="ReglasDeDocumentos"/>.
/// </summary>
public sealed class ReglasDeDocumentosTests
{
    private static readonly byte[] Pdf = [.. "%PDF-1.7\n%âãÏÓ\n1 0 obj\n"u8];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    public static TheoryData<string, FormatoDeDocumento, string, string> Validos => new()
    {
        { "pdf", FormatoDeDocumento.Pdf, "application/pdf", "pdf" },
        { "jpeg", FormatoDeDocumento.Jpeg, "image/jpeg", "jpeg" },
        { "png", FormatoDeDocumento.Png, "image/png", "png" },
    };

    private static byte[] Muestra(string nombre) => nombre switch
    {
        "pdf" => Pdf,
        "jpeg" => Jpeg,
        _ => Png,
    };

    [Theory]
    [MemberData(nameof(Validos))]
    public void Un_pdf_un_jpeg_o_un_png_se_reconocen_por_su_firma_de_bytes(string muestra, FormatoDeDocumento formato, string tipoDeContenido, string tipoCorto)
    {
        var contenido = Muestra(muestra);

        var resultado = ReglasDeDocumentos.Validar(contenido);

        Assert.True(resultado.EsExito, resultado.Error?.Mensaje);
        Assert.Equal(formato, resultado.Valor.Formato);
        Assert.Equal(tipoDeContenido, resultado.Valor.TipoDeContenido);
        Assert.Equal(tipoCorto, resultado.Valor.TipoCorto);
        Assert.Equal(contenido.Length, resultado.Valor.Tamano);
    }

    [Fact]
    public void Un_texto_con_extension_pdf_se_rechaza_porque_la_extension_no_cuenta()
    {
        // El dominio ni siquiera recibe el nombre del archivo: solo los bytes deciden.
        var resultado = ReglasDeDocumentos.Validar("Esto es un texto que alguien guardó como solicitud.pdf"u8);

        AssertNoPermitido(resultado);
    }

    [Fact]
    public void Un_archivo_vacio_se_rechaza_y_lo_dice()
    {
        var resultado = ReglasDeDocumentos.Validar([]);

        AssertNoPermitido(resultado);
        Assert.Contains("vacío", resultado.Error!.Mensaje, StringComparison.Ordinal);
    }

    public static TheoryData<byte[]> OtrosFormatos => new()
    {
        { [.. "GIF89a\u0001\u0000\u0001\u0000"u8] },
        { [.. "RIFF\u0000\u0000\u0000\u0000WEBPVP8 "u8] },
        { [.. "<svg xmlns=\"http://www.w3.org/2000/svg\"><script/></svg>"u8] },
        { [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00] }, // ZIP, también un .docx
        { [0x25, 0x50, 0x44, 0x46] }, // «%PDF» sin el guion: firma incompleta
        { [0xFF, 0xD8] }, // JPEG truncado
    };

    [Theory]
    [MemberData(nameof(OtrosFormatos))]
    public void Otros_formatos_o_firmas_incompletas_se_rechazan_con_un_mensaje_que_dice_los_formatos_permitidos(byte[] contenido)
    {
        var resultado = ReglasDeDocumentos.Validar(contenido);

        AssertNoPermitido(resultado);
        Assert.Contains("PDF, JPG o PNG", resultado.Error!.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void Un_archivo_de_5_MB_exactos_se_acepta_y_uno_de_un_byte_mas_se_rechaza_diciendo_el_limite()
    {
        var justo = ConFirma(Pdf, ReglasDeDocumentos.TamanoMaximoPorArchivo);
        var excedido = ConFirma(Pdf, ReglasDeDocumentos.TamanoMaximoPorArchivo + 1);

        var aceptado = ReglasDeDocumentos.Validar(justo);
        var rechazado = ReglasDeDocumentos.Validar(excedido);

        Assert.True(aceptado.EsExito);
        Assert.Equal(5_242_880, ReglasDeDocumentos.TamanoMaximoPorArchivo);
        Assert.Equal("archivo_demasiado_grande", rechazado.Error!.Codigo);
        Assert.Equal(TipoDeError.ContenidoDemasiadoGrande, rechazado.Error.Tipo);
        Assert.Contains("5 MB", rechazado.Error.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void La_huella_es_el_sha256_del_contenido_en_claro_en_hexadecimal_en_minusculas_y_es_estable()
    {
        var esperado = Convert.ToHexStringLower(SHA256.HashData(Png));

        Assert.Equal(esperado, ReglasDeDocumentos.Huella(Png));
        Assert.Equal(esperado, ReglasDeDocumentos.Validar(Png).Valor.Sha256);
        Assert.Equal(64, esperado.Length);
        Assert.NotEqual(ReglasDeDocumentos.Huella(Pdf), ReglasDeDocumentos.Huella(Png));
    }

    // ---------- límites por expediente ----------

    [Fact]
    public void El_decimo_archivo_cabe_y_el_undecimo_se_rechaza_diciendo_el_limite()
    {
        var decimo = ReglasDeDocumentos.ComprobarCupo(archivosActuales: 9, bytesActuales: 1_000, tamanoNuevo: 1_000);
        var undecimo = ReglasDeDocumentos.ComprobarCupo(archivosActuales: 10, bytesActuales: 1_000, tamanoNuevo: 1_000);

        Assert.True(decimo.EsExito);
        Assert.Equal("limite_de_archivos", undecimo.Error!.Codigo);
        Assert.Equal(TipoDeError.ContenidoDemasiadoGrande, undecimo.Error.Tipo);
        Assert.Contains("10 archivos", undecimo.Error.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void Llegar_a_20_MB_en_total_se_permite_y_pasarse_se_rechaza_diciendo_cuanto_queda()
    {
        const long veinteMb = 20_971_520;
        var quedan = 2 * 1_048_576L;

        var justo = ReglasDeDocumentos.ComprobarCupo(archivosActuales: 4, bytesActuales: veinteMb - quedan, tamanoNuevo: quedan);
        var excedido = ReglasDeDocumentos.ComprobarCupo(archivosActuales: 4, bytesActuales: veinteMb - quedan, tamanoNuevo: quedan + 1);

        Assert.Equal(veinteMb, ReglasDeDocumentos.TamanoMaximoPorExpediente);
        Assert.Equal(10, ReglasDeDocumentos.ArchivosMaximosPorExpediente);
        Assert.True(justo.EsExito);
        Assert.Equal("limite_de_archivos", excedido.Error!.Codigo);
        Assert.Contains("20 MB", excedido.Error.Mensaje, StringComparison.Ordinal);
        Assert.Contains("2 MB", excedido.Error.Mensaje, StringComparison.Ordinal); // lo que queda disponible (escenario 16)
    }

    [Fact]
    public void Con_el_cupo_agotado_el_mensaje_dice_que_no_queda_espacio_y_que_quite_un_archivo()
    {
        var resultado = ReglasDeDocumentos.ComprobarCupo(archivosActuales: 3, bytesActuales: ReglasDeDocumentos.TamanoMaximoPorExpediente, tamanoNuevo: 1);

        Assert.Equal("limite_de_archivos", resultado.Error!.Codigo);
        Assert.Contains("Quite", resultado.Error.Mensaje, StringComparison.Ordinal);
    }

    private static void AssertNoPermitido(Resultado resultado)
    {
        Assert.True(resultado.EsFallo);
        Assert.Equal("archivo_no_permitido", resultado.Error!.Codigo);
        Assert.Equal(TipoDeError.TipoDeContenidoNoSoportado, resultado.Error.Tipo);
    }

    private static byte[] ConFirma(byte[] firma, long tamano)
    {
        var contenido = new byte[tamano];
        firma.CopyTo(contenido, 0);
        return contenido;
    }
}
