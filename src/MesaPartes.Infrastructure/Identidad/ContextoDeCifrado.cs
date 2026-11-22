namespace MesaPartes.Infrastructure.Identidad;

/// <summary>
/// Institución activa para el cifrado y los índices ciegos (provisional de T026; T030 lo reemplaza por
/// <c>IContextoDeInstitucion</c>). Falla cerrado: si no hay institución fijada y tampoco un ámbito de plataforma
/// explícito, cualquier uso lanza <see cref="InvalidOperationException"/>; nunca se usa la clave de plataforma por defecto.
/// </summary>
public sealed class ContextoDeCifrado
{
    private Guid? _institucionId;
    private bool _plataforma;

    /// <summary>Fija la institución de la solicitud actual.</summary>
    public void FijarInstitucion(Guid institucionId)
    {
        if (institucionId == Guid.Empty)
        {
            throw new ArgumentException("El identificador de institución no puede estar vacío.", nameof(institucionId));
        }

        _institucionId = institucionId;
        _plataforma = false;
    }

    /// <summary>Declara de forma explícita el ámbito de plataforma (superadministradores).</summary>
    public void FijarPlataforma()
    {
        _institucionId = null;
        _plataforma = true;
    }

    /// <summary>Identificador con el que se piden las claves; <see cref="Guid.Empty"/> solo en la plataforma.</summary>
    public Guid IdDeClaves => _plataforma
        ? Guid.Empty
        : _institucionId ?? throw new InvalidOperationException(
            "No hay institución fijada ni ámbito de plataforma explícito; no se puede cifrar ni calcular índices.");

    /// <summary>Texto de la institución dentro de los datos asociados.</summary>
    public string Etiqueta => IdDeClaves == Guid.Empty ? "plataforma" : IdDeClaves.ToString("N");
}
