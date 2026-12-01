using System.Security.Cryptography;
using MesaPartes.Application.Puertos;

namespace MesaPartes.Application.Tests.Cifrado;

/// <summary>Contexto de institución de prueba: fijo en una institución, en plataforma o sin fijar (falla cerrado).</summary>
internal sealed class ContextoDePrueba : IContextoDeInstitucion
{
    private readonly Guid? _institucion;

    private ContextoDePrueba(Guid? institucion, bool esPlataforma)
    {
        _institucion = institucion;
        EsPlataforma = esPlataforma;
    }

    public bool EstaFijado => _institucion is not null || EsPlataforma;

    public bool EsPlataforma { get; }

    public Guid InstitucionId => !EsPlataforma && _institucion is { } id
        ? id
        : throw new InvalidOperationException("Sin institución fijada.");

    public static ContextoDePrueba DeInstitucion(Guid id) => new(id, esPlataforma: false);

    public static ContextoDePrueba DePlataforma() => new(null, esPlataforma: true);

    public static ContextoDePrueba SinFijar() => new(null, esPlataforma: false);
}

/// <summary>
/// Proveedor de claves de prueba: claves aleatorias por institución y versión, con la versión activa configurable
/// para simular una rotación.
/// </summary>
internal sealed class ProveedorDeClavesDePrueba : IProveedorDeClaves
{
    private readonly Dictionary<(Guid, int), byte[]> _datos = [];
    private readonly Dictionary<Guid, byte[]> _indices = [];
    private readonly Dictionary<Guid, int> _activas = [];

    public void FijarVersionActiva(Guid institucionId, int version) => _activas[institucionId] = version;

    public int VersionActiva(Guid institucionId) => _activas.GetValueOrDefault(institucionId, 1);

    public byte[] ObtenerClaveDeDatos(Guid institucionId, int version)
    {
        if (!_datos.TryGetValue((institucionId, version), out var clave))
        {
            clave = RandomNumberGenerator.GetBytes(32);
            _datos[(institucionId, version)] = clave;
        }

        return clave;
    }

    public byte[] ObtenerClaveDeIndice(Guid institucionId)
    {
        if (!_indices.TryGetValue(institucionId, out var clave))
        {
            clave = RandomNumberGenerator.GetBytes(32);
            _indices[institucionId] = clave;
        }

        return clave;
    }
}
