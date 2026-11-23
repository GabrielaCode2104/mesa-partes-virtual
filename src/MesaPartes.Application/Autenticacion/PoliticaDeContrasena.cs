using MesaPartes.Application.Compartido;

namespace MesaPartes.Application.Autenticacion;

/// <summary>
/// Lista de contraseñas comunes de T059 (SecLists, MIT; 12 a 128 caracteres, en minúsculas), incluida como recurso del
/// ensamblado. Se carga una sola vez.
/// </summary>
public static class ListaDeContrasenasComunes
{
    private static readonly Lazy<IReadOnlySet<string>> Lista = new(LeerDelRecurso);

    public static IReadOnlySet<string> Cargar() => Lista.Value;

    private static HashSet<string> LeerDelRecurso()
    {
        var ensamblado = typeof(ListaDeContrasenasComunes).Assembly;
        var nombre = ensamblado.GetManifestResourceNames().Single(n => n.EndsWith("contrasenas-comunes.txt", StringComparison.Ordinal));
        using var flujo = ensamblado.GetManifestResourceStream(nombre)!;
        using var lector = new StreamReader(flujo);
        var comunes = new HashSet<string>(StringComparer.Ordinal);
        while (lector.ReadLine() is { } linea)
        {
            if (linea.Length > 0)
            {
                comunes.Add(linea);
            }
        }

        return comunes;
    }
}

/// <summary>
/// Política de contraseñas de R-06 (FR-007): de 12 a 128 caracteres, sin reglas de composición, fuera de la lista de
/// contraseñas comunes (sin distinguir mayúsculas) y sin contener el DNI. Se admiten frases. Devuelve todos los códigos de
/// error a la vez.
/// </summary>
public sealed class PoliticaDeContrasena(SeguridadOptions opciones, IReadOnlySet<string> comunes)
{
    public IReadOnlyList<string> Validar(string? contrasena, string? dni)
    {
        var errores = new List<string>();
        var texto = contrasena ?? string.Empty;

        if (texto.Length < opciones.LongitudMinimaDeContrasena)
        {
            errores.Add("contrasena_corta");
        }

        if (texto.Length > opciones.LongitudMaximaDeContrasena)
        {
            errores.Add("contrasena_larga");
        }

        if (comunes.Contains(texto.ToLowerInvariant()) || comunes.Contains(texto.Trim().ToLowerInvariant()))
        {
            errores.Add("contrasena_comun");
        }

        var digitosDelDni = new string((dni ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digitosDelDni.Length > 0 && texto.Contains(digitosDelDni, StringComparison.Ordinal))
        {
            errores.Add("contrasena_con_dni");
        }

        return errores;
    }
}
