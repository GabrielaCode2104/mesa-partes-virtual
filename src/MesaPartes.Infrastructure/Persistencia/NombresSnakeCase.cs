using System.Text;

namespace MesaPartes.Infrastructure.Persistencia;

/// <summary>Conversión de nombres PascalCase a snake_case (convención de la base de datos). Es idempotente.</summary>
public static class NombresSnakeCase
{
    public static string Convertir(string nombre)
    {
        ArgumentNullException.ThrowIfNull(nombre);

        var resultado = new StringBuilder(nombre.Length + 4);
        for (var i = 0; i < nombre.Length; i++)
        {
            var actual = nombre[i];
            if (char.IsUpper(actual))
            {
                var hayAnterior = i > 0;
                var anteriorEsMinuscula = hayAnterior && (char.IsLower(nombre[i - 1]) || char.IsDigit(nombre[i - 1]));
                var finDeSigla = hayAnterior && char.IsUpper(nombre[i - 1])
                    && i + 1 < nombre.Length && char.IsLower(nombre[i + 1]);
                if (anteriorEsMinuscula || finDeSigla)
                {
                    resultado.Append('_');
                }

                resultado.Append(char.ToLowerInvariant(actual));
            }
            else
            {
                resultado.Append(actual);
            }
        }

        return resultado.ToString();
    }
}
