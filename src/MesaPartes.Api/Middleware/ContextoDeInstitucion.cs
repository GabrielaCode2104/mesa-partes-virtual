using MesaPartes.Application.Puertos;

namespace MesaPartes.Api.Middleware;

/// <summary>
/// Implementación del contexto de institución con ámbito de solicitud. El middleware de resolución de institución
/// (T032) la fija una sola vez al comienzo de la solicitud. Falla cerrado: sin institución fijada ni ámbito de
/// plataforma explícito, <see cref="InstitucionId"/> lanza excepción.
/// </summary>
public sealed class ContextoDeInstitucion : IContextoDeInstitucion, IFijadorDeContexto
{
    private Guid? _institucionId;
    private bool _plataforma;

    public bool EstaFijado => _plataforma || _institucionId is not null;

    public bool EsPlataforma => _plataforma;

    public Guid InstitucionId
    {
        get
        {
            if (_plataforma)
            {
                throw new InvalidOperationException(
                    "El ámbito de plataforma no tiene institución; las tablas de institución no se leen desde él.");
            }

            return _institucionId
                ?? throw new InvalidOperationException(
                    "No hay institución fijada ni ámbito de plataforma explícito para esta solicitud.");
        }
    }

    /// <summary>Fija la institución de la solicitud.</summary>
    public void FijarInstitucion(Guid institucionId)
    {
        if (institucionId == Guid.Empty)
        {
            throw new ArgumentException("El identificador de institución no puede estar vacío.", nameof(institucionId));
        }

        _institucionId = institucionId;
        _plataforma = false;
    }

    /// <summary>Declara de forma explícita el ámbito de plataforma.</summary>
    public void FijarPlataforma()
    {
        _institucionId = null;
        _plataforma = true;
    }
}
