using System.Collections.Concurrent;
using MesaPartes.Application.Puertos;
using MesaPartes.Domain.Compartido;

namespace MesaPartes.Infrastructure.Almacenamiento.Falso;

/// <summary>Objeto guardado por el almacén falso: contenido, tipo de contenido y control de caché.</summary>
public sealed record ObjetoDeLogotipoFalso(byte[] Contenido, string TipoDeContenido, string ControlDeCache);

/// <summary>
/// Adaptador falso de <see cref="IAlmacenDeLogotipos"/> (T081): guarda en memoria con las mismas reglas que el de R2 (validación
/// por firma de bytes, clave por hash, tipo de contenido fijado por el servidor). Lo usan las pruebas y el desarrollo local sin
/// cuenta de Cloudflare. La limpieza diferida solo se anota: no hay servidor de trabajos.
/// </summary>
public sealed class AlmacenDeLogotiposFalso(string dominioBase, bool urlsDeDesarrollo = false) : IAlmacenDeLogotipos, ILectorDeLogotiposDeDesarrollo
{
    private readonly ConcurrentDictionary<string, ObjetoDeLogotipoFalso> _objetos = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<(string Clave, TimeSpan Espera)> _eliminaciones = new();

    /// <summary>Objetos guardados, por clave.</summary>
    public IReadOnlyDictionary<string, ObjetoDeLogotipoFalso> Objetos => _objetos;

    /// <summary>Eliminaciones diferidas solicitadas, en orden.</summary>
    public IReadOnlyList<(string Clave, TimeSpan Espera)> EliminacionesProgramadas => [.. _eliminaciones];

    public Task<Resultado<LogotipoGuardado>> GuardarAsync(
        Guid institucionId, ReadOnlyMemory<byte> contenido, CancellationToken cancelacion)
    {
        var preparado = LogotipoPreparado.Preparar(institucionId, contenido.Span);
        if (preparado.EsFallo)
        {
            return Task.FromResult(Resultado.Fallo<LogotipoGuardado>(preparado.Error!));
        }

        _objetos[preparado.Valor.Clave] = new ObjetoDeLogotipoFalso(
            contenido.ToArray(), preparado.Valor.Informacion.TipoDeContenido, ClavesDeLogotipo.ControlDeCache);
        return Task.FromResult(Resultado.Exito(preparado.Valor.ALogotipoGuardado()));
    }

    public Task EliminarAsync(string clave, CancellationToken cancelacion)
    {
        LogotipoPreparado.ExigirClave(clave);
        _objetos.TryRemove(clave, out _);
        return Task.CompletedTask;
    }

    public void ProgramarEliminacion(string clave, TimeSpan espera)
    {
        LogotipoPreparado.ExigirClave(clave);
        _eliminaciones.Enqueue((clave, espera));
    }

    /// <summary>
    /// Con <c>urlsDeDesarrollo</c> (el proxy de desarrollo está delante de la API, T144) la URL es relativa al origen y pasa por
    /// el Worker; sin él, la del dominio estático, igual que el adaptador de R2.
    /// </summary>
    public string UrlPublica(string clave)
        => urlsDeDesarrollo ? ClavesDeLogotipo.UrlDeDesarrollo(clave) : ClavesDeLogotipo.UrlPublica(dominioBase, clave);

    public LogotipoLeido? Leer(string clave)
        => ClavesDeLogotipo.EsValida(clave) && _objetos.TryGetValue(clave, out var objeto)
            ? new LogotipoLeido(objeto.Contenido, objeto.TipoDeContenido, objeto.ControlDeCache)
            : null;
}
