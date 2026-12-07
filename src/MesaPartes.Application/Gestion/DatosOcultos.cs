namespace MesaPartes.Application.Gestion;

/// <summary>
/// Correo y celular del solicitante parcialmente ocultos para el personal (enmienda 23, FR-305): dicen a dónde irán los avisos sin
/// mostrar el dato completo.
/// </summary>
public static class DatosOcultos
{
    private const string Oculto = "•••";

    /// <summary>La primera letra y el dominio, por ejemplo <c>m•••••@correo.com</c>; sin un correo válido, solo puntos.</summary>
    public static string Correo(string? correo)
    {
        var arroba = correo?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        return arroba < 1 ? Oculto : $"{correo![0]}•••••{correo[arroba..]}";
    }

    /// <summary>El primer dígito y los tres últimos, por ejemplo <c>9•• ••• 123</c>.</summary>
    public static string Celular(string celular)
    {
        ArgumentNullException.ThrowIfNull(celular);
        return celular.Length < 4 ? Oculto : $"{celular[0]}•• ••• {celular[^3..]}";
    }
}
