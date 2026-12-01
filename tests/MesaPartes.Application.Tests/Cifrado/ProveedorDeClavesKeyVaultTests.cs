using System.Security.Cryptography;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// T047 (R-05, P023): la envoltura de claves con la KEK de la bóveda y la semilla de plataforma, con la bóveda falsa (sin
/// acceso a Azure). Las claves de plataforma derivadas de la semilla desenvuelta deben coincidir con las de la derivación
/// local, y una semilla corrupta o de longitud incorrecta debe impedir el arranque.
/// </summary>
public class ProveedorDeClavesKeyVaultTests
{
    private static readonly byte[] DatosAsociados = [1, 2, 3];

    private static BovedaDeClavesFalsa NuevaBoveda() => new(RandomNumberGenerator.GetBytes(32));

    private static ProveedorDeClavesKeyVault NuevoProveedor(BovedaDeClavesFalsa boveda, byte[] semilla)
        => new(boveda, boveda.Envolver(semilla));

    // ---------- Semilla de plataforma y HKDF ----------

    [Theory]
    [InlineData("datos")]
    [InlineData("indice")]
    public void La_clave_de_plataforma_con_la_semilla_desenvuelta_coincide_con_la_derivacion_actual(string proposito)
    {
        var semilla = RandomNumberGenerator.GetBytes(32);
        var proveedor = NuevoProveedor(NuevaBoveda(), semilla);

        var actual = new EnvolturaLocalDeClaveMaestra(semilla).ClaveDePlataforma(proposito);

        Assert.Equal(actual, proveedor.ClaveDePlataforma(proposito));
        Assert.Equal(32, proveedor.ClaveDePlataforma(proposito).Length);
    }

    [Fact]
    public void Las_claves_de_plataforma_son_distintas_por_proposito_y_por_semilla()
    {
        var boveda = NuevaBoveda();
        var proveedor = NuevoProveedor(boveda, RandomNumberGenerator.GetBytes(32));
        var otro = NuevoProveedor(boveda, RandomNumberGenerator.GetBytes(32));

        Assert.NotEqual(proveedor.ClaveDePlataforma("datos"), proveedor.ClaveDePlataforma("indice"));
        Assert.NotEqual(proveedor.ClaveDePlataforma("datos"), otro.ClaveDePlataforma("datos"));
        Assert.Throws<ArgumentException>(() => proveedor.ClaveDePlataforma(" "));
    }

    [Fact]
    public void Rotar_la_KEK_solo_vuelve_a_envolver_la_semilla_y_las_claves_de_plataforma_no_cambian()
    {
        var semilla = RandomNumberGenerator.GetBytes(32);
        var bovedaAnterior = NuevaBoveda();
        var bovedaNueva = NuevaBoveda();
        var antes = NuevoProveedor(bovedaAnterior, semilla);

        // Rotación: se desenvuelve con la KEK anterior y se vuelve a envolver con la nueva.
        var reenvuelta = bovedaNueva.Envolver(bovedaAnterior.Desenvolver(bovedaAnterior.Envolver(semilla)));
        var despues = new ProveedorDeClavesKeyVault(bovedaNueva, reenvuelta);

        Assert.Equal(antes.ClaveDePlataforma("datos"), despues.ClaveDePlataforma("datos"));
        Assert.Equal(antes.ClaveDePlataforma("indice"), despues.ClaveDePlataforma("indice"));
    }

    // ---------- Semilla corrupta o de longitud incorrecta ----------

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(-1)]
    public void Una_semilla_envuelta_alterada_se_rechaza(int posicion)
    {
        var boveda = NuevaBoveda();
        var envuelta = boveda.Envolver(RandomNumberGenerator.GetBytes(32));
        envuelta[posicion < 0 ? envuelta.Length - 1 : posicion] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => new ProveedorDeClavesKeyVault(boveda, envuelta));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Una_semilla_envuelta_vacia_o_truncada_se_rechaza(int longitud)
    {
        Assert.ThrowsAny<CryptographicException>(() => new ProveedorDeClavesKeyVault(NuevaBoveda(), new byte[longitud]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    [InlineData(64)]
    public void Una_semilla_que_no_tiene_256_bits_se_rechaza_aunque_este_bien_envuelta(int longitud)
    {
        var boveda = NuevaBoveda();

        var excepcion = Assert.Throws<CryptographicException>(
            () => new ProveedorDeClavesKeyVault(boveda, boveda.Envolver(RandomNumberGenerator.GetBytes(longitud))));

        Assert.Contains("256 bits", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_semilla_envuelta_con_otra_KEK_se_rechaza()
    {
        var envuelta = NuevaBoveda().Envolver(RandomNumberGenerator.GetBytes(32));

        Assert.ThrowsAny<CryptographicException>(() => new ProveedorDeClavesKeyVault(NuevaBoveda(), envuelta));
    }

    [Fact]
    public void El_constructor_rechaza_argumentos_nulos()
    {
        Assert.Throws<ArgumentNullException>(() => new ProveedorDeClavesKeyVault(null!, [1]));
        Assert.Throws<ArgumentNullException>(() => new ProveedorDeClavesKeyVault(NuevaBoveda(), null!));
    }

    // ---------- Generación de la semilla ----------

    [Fact]
    public void La_semilla_generada_se_desenvuelve_con_la_misma_KEK_y_cada_una_es_distinta()
    {
        var boveda = NuevaBoveda();

        var primera = ProveedorDeClavesKeyVault.GenerarSemillaEnvuelta(boveda);
        var segunda = ProveedorDeClavesKeyVault.GenerarSemillaEnvuelta(boveda);

        Assert.NotEqual(primera, segunda);
        Assert.Equal(32, boveda.Desenvolver(primera).Length);
        Assert.NotEqual(
            new ProveedorDeClavesKeyVault(boveda, primera).ClaveDePlataforma("datos"),
            new ProveedorDeClavesKeyVault(boveda, segunda).ClaveDePlataforma("datos"));
        Assert.Throws<ArgumentNullException>(() => ProveedorDeClavesKeyVault.GenerarSemillaEnvuelta(null!));
    }

    // ---------- Claves envueltas con datos asociados ----------

    [Fact]
    public void Envolver_y_desenvolver_devuelve_la_clave_original()
    {
        var proveedor = NuevoProveedor(NuevaBoveda(), RandomNumberGenerator.GetBytes(32));
        var clave = RandomNumberGenerator.GetBytes(32);

        var envuelta = proveedor.Envolver(clave, DatosAsociados);

        Assert.NotEqual(clave, envuelta);
        Assert.Equal(clave, proveedor.Desenvolver(envuelta, DatosAsociados));
        Assert.NotEqual(envuelta, proveedor.Envolver(clave, DatosAsociados)); // nonce distinto en cada envoltura
    }

    [Fact]
    public void Los_datos_asociados_distintos_se_rechazan()
    {
        var proveedor = NuevoProveedor(NuevaBoveda(), RandomNumberGenerator.GetBytes(32));
        var envuelta = proveedor.Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados);

        var excepcion = Assert.ThrowsAny<CryptographicException>(() => proveedor.Desenvolver(envuelta, [9]));

        Assert.Contains("datos asociados", excepcion.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_clave_envuelta_alterada_o_de_otra_KEK_no_se_desenvuelve()
    {
        var boveda = NuevaBoveda();
        var proveedor = NuevoProveedor(boveda, RandomNumberGenerator.GetBytes(32));
        var envuelta = proveedor.Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados);
        var alterada = (byte[])envuelta.Clone();
        alterada[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => proveedor.Desenvolver(alterada, DatosAsociados));
        Assert.ThrowsAny<CryptographicException>(
            () => NuevoProveedor(NuevaBoveda(), RandomNumberGenerator.GetBytes(32)).Desenvolver(envuelta, DatosAsociados));
    }

    [Fact]
    public void Un_contenido_con_formato_no_valido_se_rechaza()
    {
        var boveda = NuevaBoveda();
        var proveedor = NuevoProveedor(boveda, RandomNumberGenerator.GetBytes(32));

        // Bien envuelto por la bóveda pero demasiado corto, o con otra marca de formato: no lo produjo este proveedor.
        Assert.ThrowsAny<CryptographicException>(() => proveedor.Desenvolver(boveda.Envolver(new byte[10]), DatosAsociados));
        var otraMarca = new byte[1 + 32 + 32];
        otraMarca[0] = 2;
        Assert.ThrowsAny<CryptographicException>(() => proveedor.Desenvolver(boveda.Envolver(otraMarca), DatosAsociados));
    }

    [Fact]
    public void Envolver_y_desenvolver_rechazan_argumentos_nulos()
    {
        var proveedor = NuevoProveedor(NuevaBoveda(), RandomNumberGenerator.GetBytes(32));

        Assert.Throws<ArgumentNullException>(() => proveedor.Envolver(null!, DatosAsociados));
        Assert.Throws<ArgumentNullException>(() => proveedor.Envolver([1], null!));
        Assert.Throws<ArgumentNullException>(() => proveedor.Desenvolver(null!, DatosAsociados));
        Assert.Throws<ArgumentNullException>(() => proveedor.Desenvolver([1], null!));
    }

    // ---------- Bóveda falsa ----------

    [Fact]
    public void La_boveda_falsa_exige_una_clave_de_256_bits_y_su_semilla_de_desarrollo_es_estable()
    {
        Assert.Throws<ArgumentException>(() => new BovedaDeClavesFalsa(new byte[16]));
        Assert.Throws<ArgumentNullException>(() => new BovedaDeClavesFalsa(null!));

        var clave = RandomNumberGenerator.GetBytes(32);
        var primera = new BovedaDeClavesFalsa(clave);
        var segunda = new BovedaDeClavesFalsa(clave);

        Assert.Equal(primera.SemillaDeDesarrollo(), segunda.SemillaDeDesarrollo());
        Assert.NotEqual(primera.SemillaDeDesarrollo(), new BovedaDeClavesFalsa(RandomNumberGenerator.GetBytes(32)).SemillaDeDesarrollo());
        Assert.Equal(primera.SemillaDeDesarrollo(), segunda.Desenvolver(primera.SemillaEnvueltaDeDesarrollo()));
        Assert.Throws<ArgumentNullException>(() => primera.Envolver(null!));
        Assert.Throws<ArgumentNullException>(() => primera.Desenvolver(null!));
    }
}
