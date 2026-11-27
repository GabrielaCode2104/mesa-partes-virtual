using MesaPartes.Application.Auditoria;
using MesaPartes.Application.Instituciones;
using MesaPartes.Application.Mensajeria;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;
using MesaPartes.Domain.Instituciones;

namespace MesaPartes.Application.Tests.Instituciones;

/// <summary>Dobles de prueba de los puertos que usan los casos de uso de instituciones (T079).</summary>
internal sealed class RelojDePrueba(DateTimeOffset ahora) : IReloj
{
    public DateTimeOffset AhoraUtc { get; set; } = ahora;
}

internal sealed class ContextoDePrueba : IContextoDeInstitucion
{
    public Guid? Institucion { get; set; }

    public bool Plataforma { get; set; }

    public bool EstaFijado => Plataforma || Institucion is not null;

    public bool EsPlataforma => Plataforma;

    public Guid InstitucionId => Institucion ?? throw new InvalidOperationException("Sin institución fijada.");
}

internal sealed class RepositorioEnMemoria : IRepositorioDeInstituciones
{
    private readonly List<Institucion> _guardadas = [];
    private readonly List<Institucion> _pendientes = [];

    public IReadOnlyList<Institucion> Guardadas => _guardadas;

    public int Guardados { get; private set; }

    public int SuperadministradoresActivos { get; set; } = 2;

    /// <summary>Simula una violación de unicidad del subdominio al guardar (carrera entre dos registros).</summary>
    public bool RechazarGuardadoPorSubdominioRepetido { get; set; }

    public (string? Termino, int Pagina, int Tamano)? UltimaBusqueda { get; private set; }

    public void Sembrar(Institucion institucion) => _guardadas.Add(institucion);

    public Task<Institucion?> ObtenerAsync(Guid id, CancellationToken cancelacion)
        => Task.FromResult(_guardadas.FirstOrDefault(i => i.Id == id));

    public Task<bool> ExisteSubdominioAsync(string subdominio, CancellationToken cancelacion)
        => Task.FromResult(_guardadas.Any(i => i.Subdominio == subdominio));

    public void Agregar(Institucion institucion) => _pendientes.Add(institucion);

    public Task<bool> GuardarAsync(CancellationToken cancelacion)
    {
        if (RechazarGuardadoPorSubdominioRepetido && _pendientes.Count > 0)
        {
            _pendientes.Clear();
            return Task.FromResult(false);
        }

        _guardadas.AddRange(_pendientes);
        _pendientes.Clear();
        Guardados++;
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<Institucion>> ListarAsync(string? termino, int pagina, int tamano, CancellationToken cancelacion)
    {
        UltimaBusqueda = (termino, pagina, tamano);
        IEnumerable<Institucion> consulta = _guardadas.OrderBy(i => i.Nombre, StringComparer.Ordinal).ThenBy(i => i.Subdominio, StringComparer.Ordinal);
        if (termino is not null)
        {
            consulta = consulta.Where(i => i.Nombre.Contains(termino, StringComparison.OrdinalIgnoreCase)
                || i.Subdominio.Contains(termino, StringComparison.OrdinalIgnoreCase));
        }

        return Task.FromResult<IReadOnlyList<Institucion>>([.. consulta.Skip((pagina - 1) * tamano).Take(tamano)]);
    }

    public Task<int> ContarSuperadministradoresActivosAsync(CancellationToken cancelacion) => Task.FromResult(SuperadministradoresActivos);

    /// <summary>Instituciones cuya invitación de administrador ya fue activada (T149).</summary>
    public HashSet<Guid> IdsConAdministrador { get; } = [];

    public Task<IReadOnlySet<Guid>> IdsConAdministradorAsync(CancellationToken cancelacion)
        => Task.FromResult<IReadOnlySet<Guid>>(IdsConAdministrador.ToHashSet());
}

internal sealed class InvitadorDePrueba : IInvitadorDelPrimerAdministrador
{
    public List<(Guid Institucion, string Subdominio, string Nombre, NuevoAdministrador Administrador, Guid CreadaPor)> Llamadas { get; } = [];

    public ErrorDeDominio? Fallo { get; set; }

    public Exception? Excepcion { get; set; }

    public Task<Resultado> InvitarAsync(
        Guid institucionId, string subdominio, string nombreDeInstitucion, NuevoAdministrador administrador, Guid creadaPor,
        CancellationToken cancelacion)
    {
        Llamadas.Add((institucionId, subdominio, nombreDeInstitucion, administrador, creadaPor));
        if (Excepcion is not null)
        {
            throw Excepcion;
        }

        return Task.FromResult(Fallo is null ? Resultado.Exito() : Resultado.Fallo(Fallo));
    }
}

internal sealed class RevocadorDePrueba : IRevocadorDeSesionesDeInstitucion
{
    public List<(Guid Institucion, string Motivo)> Llamadas { get; } = [];

    public Task<int> RevocarAsync(Guid institucionId, string motivo, CancellationToken cancelacion)
    {
        Llamadas.Add((institucionId, motivo));
        return Task.FromResult(3);
    }
}

internal sealed class CacheDePrueba : ICacheDeInstitucion
{
    public List<(Guid? Institucion, string Clave)> Invalidadas { get; } = [];

    public int Fabricaciones { get; private set; }

    public Dictionary<string, object> Valores { get; } = [];

    public async ValueTask<T> ObtenerOCrearAsync<T>(
        Guid? institucionId, string clave, Func<CancellationToken, ValueTask<T>> fabrica, TimeSpan vigencia,
        IEnumerable<string>? etiquetas = null, bool soloEnMemoria = false, CancellationToken cancelacion = default)
    {
        var llave = $"{institucionId}|{clave}";
        if (Valores.TryGetValue(llave, out var existente))
        {
            return (T)existente;
        }

        Fabricaciones++;
        var valor = await fabrica(cancelacion);
        Valores[llave] = valor!;
        return valor;
    }

    public ValueTask InvalidarAsync(Guid? institucionId, string clave, CancellationToken cancelacion = default)
    {
        Invalidadas.Add((institucionId, clave));
        Valores.Remove($"{institucionId}|{clave}");
        return ValueTask.CompletedTask;
    }

    public ValueTask InvalidarEtiquetaAsync(string etiqueta, CancellationToken cancelacion = default) => ValueTask.CompletedTask;
}

internal sealed class AuditoriaDePrueba : IRegistroDeAuditoria
{
    public List<SolicitudDeAuditoria> Eventos { get; } = [];

    public void Registrar(SolicitudDeAuditoria solicitud) => Eventos.Add(solicitud);
}

internal sealed class BandejaDePrueba : IBandejaDeSalida
{
    public int Publicaciones { get; private set; }

    public bool FallarAlPublicar { get; set; }

    public Guid Encolar(CanalDeMensaje canal, string plantilla, string destinatario, IReadOnlyDictionary<string, string> parametros)
        => Guid.CreateVersion7();

    public Task PublicarPendientesAsync(CancellationToken cancelacion = default)
    {
        Publicaciones++;
        return FallarAlPublicar ? throw new InvalidOperationException("No hay servidor de trabajos.") : Task.CompletedTask;
    }
}
