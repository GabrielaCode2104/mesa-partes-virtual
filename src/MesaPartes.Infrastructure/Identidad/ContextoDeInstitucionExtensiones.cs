using MesaPartes.Application.Puertos;

namespace MesaPartes.Infrastructure.Identidad;

/// <summary>Valores derivados del contexto de institución para el cifrado y los índices ciegos.</summary>
public static class ContextoDeInstitucionExtensiones
{
    /// <summary>
    /// Identificador con el que se piden las claves: la institución, o <see cref="Guid.Empty"/> únicamente cuando el
    /// ámbito de plataforma se declaró de forma explícita. Sin institución ni ámbito de plataforma lanza excepción.
    /// </summary>
    public static Guid IdDeClaves(this IContextoDeInstitucion contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        return contexto.EsPlataforma ? Guid.Empty : contexto.InstitucionId;
    }

    /// <summary>Texto de la institución dentro de los datos asociados del cifrado.</summary>
    public static string Etiqueta(this IContextoDeInstitucion contexto)
    {
        var id = contexto.IdDeClaves();
        return id == Guid.Empty ? "plataforma" : id.ToString("N");
    }
}
