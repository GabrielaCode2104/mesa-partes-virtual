namespace MesaPartes.Application.Gestion;

/// <summary>
/// Correo y celular del solicitante parcialmente ocultos para el personal (enmienda 23, FR-305): dicen a dónde irán los avisos sin
/// mostrar el dato completo.
/// </summary>
public static class DatosOcultos
{
    /// <summary>La primera letra y el dominio, por ejemplo <c>m•••••@correo.com</c>.</summary>
    public static string Correo(string? correo) => throw new NotImplementedException();

    /// <summary>El primer dígito y los tres últimos, por ejemplo <c>9•• ••• 123</c>.</summary>
    public static string Celular(string celular) => throw new NotImplementedException();
}
