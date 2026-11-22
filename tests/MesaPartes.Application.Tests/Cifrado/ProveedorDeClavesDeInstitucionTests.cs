using System.Security.Cryptography;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Seguridad;
using MesaPartes.Infrastructure.Cifrado;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>
/// Pruebas del proveedor de claves por institución (T042, R-05): creación al primer uso, claves siempre envueltas,
/// versiones conservadas y caché en memoria de 10 minutos.
/// </summary>
public class ProveedorDeClavesDeInstitucionTests
{
    private static readonly Guid Institucion = Guid.CreateVersion7();

    private readonly RepositorioEnMemoria _repositorio = new();
    private readonly RelojDePrueba _reloj = new();
    private readonly EnvolturaLocalDeClaveMaestra _envoltura = new(RandomNumberGenerator.GetBytes(32));

    private ProveedorDeClavesDeInstitucion Crear() => new(_repositorio, _envoltura, _reloj);

    [Fact]
    public void Al_primer_uso_crea_la_version_1_activa()
    {
        var proveedor = Crear();

        Assert.Equal(1, proveedor.VersionActiva(Institucion));

        var fila = Assert.Single(_repositorio.Filas);
        Assert.True(fila.EsActiva);
        Assert.Equal(Institucion, fila.InstitucionPropietariaId);
        Assert.Equal(_reloj.AhoraUtc, fila.CreadaEn);
    }

    [Fact]
    public void Las_claves_guardadas_estan_envueltas_y_no_en_claro()
    {
        var proveedor = Crear();
        var dek = proveedor.ObtenerClaveDeDatos(Institucion, proveedor.VersionActiva(Institucion));
        var claveDeIndice = proveedor.ObtenerClaveDeIndice(Institucion);

        var fila = Assert.Single(_repositorio.Filas);
        Assert.NotEqual(dek, fila.DekEnvuelta);
        Assert.NotEqual(claveDeIndice, fila.ClaveIndiceEnvuelta);
        Assert.False(fila.DekEnvuelta.AsSpan().IndexOf(dek) >= 0, "La DEK aparece en claro dentro de la fila guardada.");
        Assert.False(fila.ClaveIndiceEnvuelta.AsSpan().IndexOf(claveDeIndice) >= 0, "La clave de índice aparece en claro.");
        Assert.Equal(dek, _envoltura.Desenvolver(fila.DekEnvuelta, DatosAsociados(Institucion, "datos", 1)));
        Assert.Equal(claveDeIndice, _envoltura.Desenvolver(fila.ClaveIndiceEnvuelta, DatosAsociados(Institucion, "indice", 1)));
    }

    [Fact]
    public void La_clave_envuelta_de_una_institucion_no_se_desenvuelve_como_la_de_otra()
    {
        var proveedor = Crear();
        proveedor.ObtenerClaveDeDatos(Institucion, 1);
        var fila = Assert.Single(_repositorio.Filas);

        Assert.ThrowsAny<CryptographicException>(
            () => _envoltura.Desenvolver(fila.DekEnvuelta, DatosAsociados(Guid.CreateVersion7(), "datos", 1)));
        Assert.ThrowsAny<CryptographicException>(
            () => _envoltura.Desenvolver(fila.DekEnvuelta, DatosAsociados(Institucion, "indice", 1)));
    }

    [Fact]
    public void Un_segundo_proveedor_obtiene_las_mismas_claves_guardadas()
    {
        var primero = Crear();
        var dek = primero.ObtenerClaveDeDatos(Institucion, 1);

        var segundo = Crear();

        Assert.Equal(dek, segundo.ObtenerClaveDeDatos(Institucion, 1));
        Assert.Single(_repositorio.Filas);
    }

    [Fact]
    public void Las_claves_de_instituciones_distintas_son_distintas()
    {
        var proveedor = Crear();

        Assert.NotEqual(
            proveedor.ObtenerClaveDeDatos(Institucion, 1), proveedor.ObtenerClaveDeDatos(Guid.CreateVersion7(), 1));
    }

    [Fact]
    public void La_cache_conserva_la_clave_durante_diez_minutos_y_luego_vuelve_a_leer()
    {
        var proveedor = Crear();
        proveedor.ObtenerClaveDeDatos(Institucion, 1);
        var lecturas = _repositorio.Lecturas;

        _reloj.Avanzar(TimeSpan.FromMinutes(9));
        proveedor.ObtenerClaveDeDatos(Institucion, 1);
        Assert.Equal(lecturas, _repositorio.Lecturas); // dentro de la vida de la caché: sin ir a la base

        _reloj.Avanzar(TimeSpan.FromMinutes(2));
        proveedor.ObtenerClaveDeDatos(Institucion, 1);
        Assert.True(_repositorio.Lecturas > lecturas); // vencida: vuelve a leer y desenvolver
    }

    [Fact]
    public void La_vida_de_la_cache_es_de_diez_minutos()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), ProveedorDeClavesDeInstitucion.VidaDeLaCache);
    }

    [Fact]
    public void Las_versiones_anteriores_se_conservan_para_descifrar_datos_antiguos()
    {
        var proveedor = Crear();
        var dekV1 = proveedor.ObtenerClaveDeDatos(Institucion, 1);

        // Rotación: la versión 1 se retira y la 2 pasa a ser la activa.
        var v1 = _repositorio.Filas.Single();
        _repositorio.Filas[0] = Copiar(v1, esActiva: false, retiradaEn: _reloj.AhoraUtc);
        _repositorio.Filas.Add(new ClaveInstitucion
        {
            InstitucionPropietariaId = Institucion,
            Version = 2,
            EsActiva = true,
            DekEnvuelta = _envoltura.Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados(Institucion, "datos", 2)),
            ClaveIndiceEnvuelta = _envoltura.Envolver(RandomNumberGenerator.GetBytes(32), DatosAsociados(Institucion, "indice", 2)),
            CreadaEn = _reloj.AhoraUtc,
        });
        _reloj.Avanzar(TimeSpan.FromMinutes(11));

        Assert.Equal(2, proveedor.VersionActiva(Institucion));
        Assert.Equal(dekV1, proveedor.ObtenerClaveDeDatos(Institucion, 1));
        Assert.NotEqual(dekV1, proveedor.ObtenerClaveDeDatos(Institucion, 2));
    }

    [Fact]
    public void Una_version_inexistente_lanza_KeyNotFoundException()
    {
        var proveedor = Crear();
        proveedor.VersionActiva(Institucion);

        Assert.Throws<KeyNotFoundException>(() => proveedor.ObtenerClaveDeDatos(Institucion, 7));
    }

    [Fact]
    public void Si_otra_solicitud_crea_las_claves_a_la_vez_se_usan_las_guardadas()
    {
        _repositorio.SimularCreacionConcurrente = true;
        var proveedor = Crear();

        var version = proveedor.VersionActiva(Institucion);

        Assert.Equal(1, version);
        Assert.Single(_repositorio.Filas);
    }

    [Fact]
    public void Las_claves_de_plataforma_no_se_guardan_en_la_tabla_y_son_estables()
    {
        var proveedor = Crear();

        var dek = proveedor.ObtenerClaveDeDatos(Guid.Empty, proveedor.VersionActiva(Guid.Empty));

        Assert.Empty(_repositorio.Filas);
        Assert.Equal(32, dek.Length);
        Assert.Equal(dek, Crear().ObtenerClaveDeDatos(Guid.Empty, 1));
        Assert.NotEqual(dek, proveedor.ObtenerClaveDeIndice(Guid.Empty));
        Assert.NotEqual(dek, proveedor.ObtenerClaveDeDatos(Institucion, 1));
    }

    private static byte[] DatosAsociados(Guid institucionId, string proposito, int version)
        => System.Text.Encoding.UTF8.GetBytes($"{institucionId:N}|{proposito}|{version}");

    private static ClaveInstitucion Copiar(ClaveInstitucion origen, bool esActiva, DateTimeOffset? retiradaEn) => new()
    {
        InstitucionPropietariaId = origen.InstitucionPropietariaId,
        Version = origen.Version,
        EsActiva = esActiva,
        DekEnvuelta = origen.DekEnvuelta,
        ClaveIndiceEnvuelta = origen.ClaveIndiceEnvuelta,
        CreadaEn = origen.CreadaEn,
        RetiradaEn = retiradaEn,
    };

    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; private set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

        public void Avanzar(TimeSpan duracion) => AhoraUtc += duracion;
    }

    private sealed class RepositorioEnMemoria : IRepositorioDeClaves
    {
        public List<ClaveInstitucion> Filas { get; } = [];

        public int Lecturas { get; private set; }

        /// <summary>Simula que otra solicitud guarda sus claves justo antes de que esta intente agregarlas.</summary>
        public bool SimularCreacionConcurrente { get; set; }

        public ClaveInstitucion? ObtenerActiva(Guid institucionId)
        {
            Lecturas++;
            return Filas.SingleOrDefault(c => c.InstitucionPropietariaId == institucionId && c.EsActiva);
        }

        public ClaveInstitucion? Obtener(Guid institucionId, int version)
        {
            Lecturas++;
            return Filas.SingleOrDefault(c => c.InstitucionPropietariaId == institucionId && c.Version == version);
        }

        public bool Agregar(ClaveInstitucion clave)
        {
            if (SimularCreacionConcurrente)
            {
                SimularCreacionConcurrente = false;
                Filas.Add(Copiar(clave, clave.EsActiva, clave.RetiradaEn));
                return false;
            }

            Filas.Add(clave);
            return true;
        }
    }
}
