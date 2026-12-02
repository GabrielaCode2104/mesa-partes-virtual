using System.Security.Cryptography;
using MesaPartes.Application.Puertos;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// Pruebas del cifrado de sobre AES-256-GCM (T041, FR-034, R-05). Se escriben antes de la implementación de T042
/// y deben fallar hasta que exista <see cref="IProtectorDeDatos"/> en <c>MesaPartes.Infrastructure.Cifrado</c>.
/// </summary>
public class ProtectorDeDatosTests
{
    private static readonly Guid InstitucionA = Guid.CreateVersion7();
    private static readonly Guid InstitucionB = Guid.CreateVersion7();
    private static readonly Guid Fila = Guid.CreateVersion7();

    private readonly ProveedorDeClavesDePrueba _claves = new();

    private ProtectorDeDatos Crear(IContextoDeInstitucion contexto) => new(_claves, contexto);

    [Fact]
    public void El_protector_implementa_el_puerto_de_Application()
    {
        Assert.IsAssignableFrom<IProtectorDeDatos>(Crear(ContextoDePrueba.DeInstitucion(InstitucionA)));
    }

    [Fact]
    public void Cifrar_y_descifrar_devuelve_el_texto_original()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        var sobre = protector.Cifrar("Rosa Quispe Mamani", "usuarios", "nombres", Fila);

        Assert.Equal("Rosa Quispe Mamani", protector.Descifrar(sobre, "usuarios", "nombres", Fila));
    }

    [Fact]
    public void Los_bytes_de_un_documento_se_cifran_y_solo_se_descifran_con_los_mismos_datos_asociados()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        byte[] documento = [0x25, 0x50, 0x44, 0x46, 0x00, 0xFF, 0x10];

        var sobre = protector.CifrarBytes(documento, "adjuntos", "contenido", Fila);

        Assert.Equal(documento, protector.DescifrarBytes(sobre, "adjuntos", "contenido", Fila));
        Assert.Equal(-1, sobre.AsSpan().IndexOf(documento.AsSpan(0, 4)));
        Assert.ThrowsAny<CryptographicException>(() => protector.DescifrarBytes(sobre, "adjuntos", "contenido", Guid.CreateVersion7()));
        Assert.ThrowsAny<CryptographicException>(
            () => Crear(ContextoDePrueba.DeInstitucion(InstitucionB)).DescifrarBytes(sobre, "adjuntos", "contenido", Fila));
    }

    [Fact]
    public void El_sobre_no_contiene_el_texto_en_claro()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        var sobre = protector.Cifrar("45678912", "usuarios", "dni", Fila);

        Assert.DoesNotContain("45678912", System.Text.Encoding.UTF8.GetString(sobre));
    }

    [Theory]
    [InlineData("otra_tabla", "nombres", false)]
    [InlineData("usuarios", "otra_columna", false)]
    [InlineData("usuarios", "nombres", true)]
    public void Descifrar_con_datos_asociados_distintos_se_rechaza(string tabla, string columna, bool cambiaLaFila)
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        var sobre = protector.Cifrar("valor", "usuarios", "nombres", Fila);
        var fila = cambiaLaFila ? Guid.CreateVersion7() : Fila;

        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(sobre, tabla, columna, fila));
    }

    [Fact]
    public void Un_valor_copiado_a_otra_institucion_no_se_descifra()
    {
        var deA = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        var deB = Crear(ContextoDePrueba.DeInstitucion(InstitucionB));
        var sobre = deA.Cifrar("valor", "usuarios", "correo", Fila);

        Assert.ThrowsAny<CryptographicException>(() => deB.Descifrar(sobre, "usuarios", "correo", Fila));
    }

    [Fact]
    public void Un_valor_alterado_se_rechaza()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        var sobre = protector.Cifrar("valor", "usuarios", "celular", Fila);
        sobre[^20] ^= 0x01; // un bit del texto cifrado o de la etiqueta

        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar(sobre, "usuarios", "celular", Fila));
    }

    [Fact]
    public void Un_valor_con_formato_invalido_se_rechaza()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        Assert.ThrowsAny<CryptographicException>(() => protector.Descifrar([1, 2, 3], "usuarios", "celular", Fila));
    }

    [Fact]
    public void Cada_cifrado_usa_un_nonce_distinto()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        var nonces = Enumerable.Range(0, 200)
            .Select(_ => protector.Cifrar("mismo valor", "usuarios", "nombres", Fila))
            .Select(sobre => Convert.ToHexString(sobre.AsSpan(5, 12))) // formato (1) + versión de clave (4) + nonce (12)
            .ToList();

        Assert.Equal(nonces.Count, nonces.Distinct().Count());
    }

    [Fact]
    public void El_encabezado_lleva_la_version_de_la_clave_activa()
    {
        _claves.FijarVersionActiva(InstitucionA, 3);
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));

        var sobre = protector.Cifrar("valor", "usuarios", "nombres", Fila);

        Assert.Equal(3, SobreAesGcm.LeerVersionDeClave(sobre));
    }

    [Fact]
    public void Tras_una_rotacion_los_valores_antiguos_se_descifran_con_su_version()
    {
        var protector = Crear(ContextoDePrueba.DeInstitucion(InstitucionA));
        var antiguo = protector.Cifrar("antiguo", "usuarios", "nombres", Fila);

        _claves.FijarVersionActiva(InstitucionA, 2);
        var nuevo = protector.Cifrar("nuevo", "usuarios", "nombres", Fila);

        Assert.Equal(1, SobreAesGcm.LeerVersionDeClave(antiguo));
        Assert.Equal(2, SobreAesGcm.LeerVersionDeClave(nuevo));
        Assert.Equal("antiguo", protector.Descifrar(antiguo, "usuarios", "nombres", Fila));
        Assert.Equal("nuevo", protector.Descifrar(nuevo, "usuarios", "nombres", Fila));
    }

    [Fact]
    public void Sin_institucion_fijada_ni_ambito_de_plataforma_se_falla_cerrado()
    {
        var protector = Crear(ContextoDePrueba.SinFijar());

        Assert.Throws<InvalidOperationException>(() => protector.Cifrar("valor", "usuarios", "nombres", Fila));
    }

    [Fact]
    public void El_ambito_de_plataforma_declarado_cifra_y_descifra_con_su_propia_clave()
    {
        var protector = Crear(ContextoDePrueba.DePlataforma());

        var sobre = protector.Cifrar("valor", "usuarios", "nombres", Fila);

        Assert.Equal("valor", protector.Descifrar(sobre, "usuarios", "nombres", Fila));
        Assert.ThrowsAny<CryptographicException>(() =>
            Crear(ContextoDePrueba.DeInstitucion(InstitucionA)).Descifrar(sobre, "usuarios", "nombres", Fila));
    }
}
