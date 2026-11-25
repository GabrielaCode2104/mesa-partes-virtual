using System.Text;

namespace MesaPartes.Application.Tests.Almacenamiento;

/// <summary>Imágenes mínimas con un encabezado válido (firma y dimensiones), para probar la validación del logotipo.</summary>
internal static class Imagenes
{
    public static byte[] Png(int ancho, int alto, int relleno = 0)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 };
        bytes.AddRange(Encoding.ASCII.GetBytes("IHDR"));
        bytes.AddRange([(byte)(ancho >> 24), (byte)(ancho >> 16), (byte)(ancho >> 8), (byte)ancho]);
        bytes.AddRange([(byte)(alto >> 24), (byte)(alto >> 16), (byte)(alto >> 8), (byte)alto]);
        bytes.AddRange([8, 6, 0, 0, 0, 0, 0, 0, 0]);
        bytes.AddRange(new byte[relleno]);
        return [.. bytes];
    }

    public static byte[] Jpeg(int ancho, int alto)
    {
        var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x0B, 0x08 };
        bytes.AddRange([(byte)(alto >> 8), (byte)alto, (byte)(ancho >> 8), (byte)ancho]);
        bytes.AddRange([0x01, 0x01, 0x11, 0x00, 0xFF, 0xD9]);
        return [.. bytes];
    }

    public static byte[] WebP(int ancho, int alto)
    {
        var carga = new List<byte> { 0x2F };
        carga.AddRange(BitConverter.GetBytes((uint)(ancho - 1) | ((uint)(alto - 1) << 14)));
        var cuerpo = new List<byte>();
        cuerpo.AddRange(Encoding.ASCII.GetBytes("WEBPVP8L"));
        cuerpo.AddRange(BitConverter.GetBytes((uint)carga.Count));
        cuerpo.AddRange(carga);
        var bytes = new List<byte>();
        bytes.AddRange(Encoding.ASCII.GetBytes("RIFF"));
        bytes.AddRange(BitConverter.GetBytes((uint)cuerpo.Count));
        bytes.AddRange(cuerpo);
        return [.. bytes];
    }
}
