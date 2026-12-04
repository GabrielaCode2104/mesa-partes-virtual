using System.Text;

namespace MesaPartes.Architecture.Tests;

/// <summary>Una cadena de texto del código C# con la sentencia que la contiene, para decidir si la ve una persona.</summary>
/// <param name="Texto">Contenido de la cadena; en las interpoladas cada expresión se reemplaza por <c>{}</c>.</param>
/// <param name="PrefijoDeLaSentencia">Código de la sentencia que va antes de la cadena (por ejemplo <c>throw new X(</c>).</param>
/// <param name="EsCruda">Verdadero para una cadena entre tres comillas (en el proyecto es SQL, salvo la página del simulador).</param>
internal sealed record TextoDelCodigo(string Texto, string PrefijoDeLaSentencia, bool EsCruda);

/// <summary>Extrae las cadenas de un archivo C# sin mirar comentarios ni caracteres (T372, RNF-29 a).</summary>
internal static class ExtractorDeTextosDeCsharp
{
    public static IReadOnlyList<TextoDelCodigo> Extraer(string codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        var textos = new List<TextoDelCodigo>();
        var inicioDeSentencia = 0;
        var i = 0;

        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (c == '/' && i + 1 < codigo.Length && codigo[i + 1] == '/')
            {
                i = FinDeLinea(codigo, i);
            }
            else if (c == '/' && i + 1 < codigo.Length && codigo[i + 1] == '*')
            {
                var fin = codigo.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = fin < 0 ? codigo.Length : fin + 2;
            }
            else if (c == '\'')
            {
                i = FinDeCaracter(codigo, i);
            }
            else if (c is '"' or '$' or '@' && EmpiezaCadena(codigo, i))
            {
                var inicio = i;
                var (texto, fin, cruda) = LeerCadena(codigo, i);
                textos.Add(new TextoDelCodigo(texto, codigo[inicioDeSentencia..inicio], cruda));
                i = fin;
            }
            else
            {
                if (c is ';' or '{' or '}')
                {
                    inicioDeSentencia = i + 1;
                }

                i++;
            }
        }

        return textos;
    }

    private static int FinDeLinea(string codigo, int desde)
    {
        var fin = codigo.IndexOf('\n', desde);
        return fin < 0 ? codigo.Length : fin;
    }

    private static int FinDeCaracter(string codigo, int desde)
    {
        var i = desde + 1;
        while (i < codigo.Length && codigo[i] != '\'')
        {
            i += codigo[i] == '\\' ? 2 : 1;
        }

        return Math.Min(i + 1, codigo.Length);
    }

    /// <summary>Una cadena empieza con <c>"</c>, <c>$"</c>, <c>@"</c>, <c>$@"</c> o <c>@$"</c>.</summary>
    private static bool EmpiezaCadena(string codigo, int i)
    {
        var j = i;
        while (j < codigo.Length && codigo[j] is '$' or '@')
        {
            j++;
        }

        return j < codigo.Length && codigo[j] == '"';
    }

    /// <summary>Lee una cadena desde su primer carácter y devuelve su texto, el índice siguiente y si es cruda.</summary>
    private static (string Texto, int Fin, bool Cruda) LeerCadena(string codigo, int desde)
    {
        var i = desde;
        var interpolada = false;
        var literal = false;
        while (codigo[i] != '"')
        {
            interpolada |= codigo[i] == '$';
            literal |= codigo[i] == '@';
            i++;
        }

        if (codigo.AsSpan(i).StartsWith("\"\"\""))
        {
            var fin = codigo.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
            fin = fin < 0 ? codigo.Length : fin;
            var contenido = codigo[(i + 3)..fin];
            return (interpolada ? ReemplazarExpresiones(contenido) : contenido, Math.Min(fin + 3, codigo.Length), true);
        }

        i++;
        var texto = new StringBuilder();
        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (c == '"')
            {
                if (literal && i + 1 < codigo.Length && codigo[i + 1] == '"')
                {
                    texto.Append('"');
                    i += 2;
                    continue;
                }

                return (texto.ToString(), i + 1, false);
            }

            if (c == '\\' && !literal)
            {
                texto.Append(i + 1 < codigo.Length ? codigo[i + 1] : '\\');
                i += 2;
            }
            else if (c == '{' && interpolada)
            {
                if (i + 1 < codigo.Length && codigo[i + 1] == '{')
                {
                    texto.Append('{');
                    i += 2;
                    continue;
                }

                texto.Append("{}");
                i = FinDeExpresion(codigo, i);
            }
            else
            {
                texto.Append(c);
                i++;
            }
        }

        return (texto.ToString(), i, false);
    }

    /// <summary>Salta una expresión interpolada <c>{...}</c>, que puede contener cadenas con llaves o comillas.</summary>
    private static int FinDeExpresion(string codigo, int desde)
    {
        var profundidad = 0;
        var i = desde;
        while (i < codigo.Length)
        {
            var c = codigo[i];
            if (c == '"')
            {
                i = LeerCadena(codigo, i).Fin;
                continue;
            }

            if (c == '{')
            {
                profundidad++;
            }
            else if (c == '}' && --profundidad == 0)
            {
                return i + 1;
            }

            i++;
        }

        return i;
    }

    private static string ReemplazarExpresiones(string contenido)
    {
        var texto = new StringBuilder();
        var i = 0;
        while (i < contenido.Length)
        {
            if (contenido[i] == '{')
            {
                texto.Append("{}");
                i = FinDeExpresion(contenido, i);
            }
            else
            {
                texto.Append(contenido[i]);
                i++;
            }
        }

        return texto.ToString();
    }
}
