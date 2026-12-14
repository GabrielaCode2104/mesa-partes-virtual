using MesaPartes.Domain.Documentos;

namespace MesaPartes.Domain.Tests.Documentos;

/// <summary>T488 (enmienda 32, FR-309, FR-311): el documento interno de una oficina guarda su área, su autor y la hora.</summary>
public sealed class DocumentoInternoTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];

    [Fact]
    public void Un_documento_interno_guarda_rol_area_autor_hora_y_una_clave_de_objeto_sin_datos_personales()
    {
        var institucion = Guid.NewGuid();
        var expediente = Guid.NewGuid();
        var area = Guid.NewGuid();
        var autor = Guid.NewGuid();
        var ahora = new DateTimeOffset(2026, 9, 2, 15, 0, 0, TimeSpan.Zero);
        var documento = ReglasDeDocumentos.Validar(Png).Valor;

        var interno = Adjunto.DeInterno(institucion, expediente, "Informe de Rosa Pérez.png", documento, area, autor, ahora);

        Assert.Equal(RolDeAdjunto.Interno, interno.Rol);
        Assert.Equal(expediente, interno.ExpedienteId);
        Assert.Equal(area, interno.AreaId);
        Assert.Equal(autor, interno.SubidoPorId);
        Assert.Equal(ahora, interno.SubidoEn);
        Assert.Equal("png", interno.TipoContenido);
        Assert.Equal(documento.Sha256, interno.Sha256);
        Assert.StartsWith($"instituciones/{institucion:D}/expedientes/{expediente:D}/", interno.ClaveObjeto);
        Assert.DoesNotContain("Rosa", interno.ClaveObjeto);
    }
}
