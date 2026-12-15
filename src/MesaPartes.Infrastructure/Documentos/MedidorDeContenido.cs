using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;

namespace MesaPartes.Infrastructure.Documentos;

/// <summary>
/// Mide hasta dónde llega el contenido de una página del original (T516, FR-327, R-235), para saber si el sello cabe en el margen
/// inferior sin tapar nada. Recorre los operadores de dibujo de la página llevando la matriz de transformación y toma el punto más
/// bajo de lo que se dibuja: texto, trazos rellenados o dibujados, imágenes y formularios. Es conservador: lo que no puede medir con
/// certeza (sombreados, una página rotada o con origen distinto de cero, un contenido que no se puede leer) cuenta como que llega
/// hasta el borde, y entonces el sello va en una página final.
/// </summary>
public static class MedidorDeContenido
{
    /// <summary>
    /// La altura, en puntos desde el borde inferior de la página, del punto más bajo que se dibuja; la altura completa si la página
    /// está vacía y <c>0</c> si no se puede medir.
    /// </summary>
    public static double EspacioLibreAbajo(PdfPage pagina)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        try
        {
            var caja = pagina.MediaBox;
            if (pagina.Rotate % 360 != 0 || caja.X1 != 0 || caja.Y1 != 0)
            {
                return 0;
            }

            var secuencia = ContentReader.ReadContent(pagina);
            var masBajo = Recorrer(secuencia, pagina.Height.Point);
            return Math.Max(0, masBajo);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Un contenido que no se puede interpretar no se arriesga a tapar: se pide página final.
            return 0;
        }
    }

    private static double Recorrer(CSequence secuencia, double alto)
    {
        var masBajo = alto;
        var pila = new Stack<double[]>();
        var matriz = Identidad;
        var texto = Identidad;
        var lineaDeTexto = Identidad;
        var interlineado = 0.0;
        var cuerpo = 10.0;
        var trazo = new List<double>();

        void Punto(double x, double y)
        {
            var (_, yy) = Aplicar(matriz, x, y);
            trazo.Add(yy);
        }

        void Rastro(double y) => masBajo = Math.Min(masBajo, y);

        void SiguienteLinea(double tx, double ty)
        {
            lineaDeTexto = Multiplicar(Traslacion(tx, ty), lineaDeTexto);
            texto = lineaDeTexto;
        }

        void MarcarTexto()
        {
            // La línea base queda en el origen del texto; el descendente de la letra baja hasta un cuarto del cuerpo.
            var compuesta = Multiplicar(texto, matriz);
            var escala = Math.Max(Math.Abs(compuesta[3]), Math.Abs(compuesta[1]));
            Rastro(compuesta[5] - (cuerpo * escala * 0.3));
        }

        foreach (var objeto in secuencia)
        {
            if (objeto is not COperator operador)
            {
                continue;
            }

            var nombre = operador.OpCode.Name;
            var operandos = operador.Operands;
            switch (nombre)
            {
                case "q":
                    pila.Push(matriz);
                    break;
                case "Q":
                    if (pila.Count > 0)
                    {
                        matriz = pila.Pop();
                    }

                    break;
                case "cm":
                    matriz = Multiplicar(Numeros(operandos, 6), matriz);
                    break;
                case "BT":
                    texto = Identidad;
                    lineaDeTexto = Identidad;
                    break;
                case "Tm":
                    texto = Numeros(operandos, 6);
                    lineaDeTexto = texto;
                    break;
                case "Td":
                    var td = Numeros(operandos, 2);
                    SiguienteLinea(td[0], td[1]);
                    break;
                case "TD":
                    var tdd = Numeros(operandos, 2);
                    interlineado = -tdd[1];
                    SiguienteLinea(tdd[0], tdd[1]);
                    break;
                case "TL":
                    interlineado = Numeros(operandos, 1)[0];
                    break;
                case "Tf":
                    cuerpo = Math.Abs(Numero(operandos[operandos.Count - 1]));
                    break;
                case "T*":
                    SiguienteLinea(0, -interlineado);
                    break;
                case "'":
                case "\"":
                    SiguienteLinea(0, -interlineado);
                    MarcarTexto();
                    break;
                case "Tj":
                case "TJ":
                    MarcarTexto();
                    break;
                case "m":
                case "l":
                    var punto = Numeros(operandos, 2);
                    Punto(punto[0], punto[1]);
                    break;
                case "c":
                    var curva = Numeros(operandos, 6);
                    Punto(curva[0], curva[1]);
                    Punto(curva[2], curva[3]);
                    Punto(curva[4], curva[5]);
                    break;
                case "v":
                case "y":
                    var curvaCorta = Numeros(operandos, 4);
                    Punto(curvaCorta[0], curvaCorta[1]);
                    Punto(curvaCorta[2], curvaCorta[3]);
                    break;
                case "re":
                    var rectangulo = Numeros(operandos, 4);
                    Punto(rectangulo[0], rectangulo[1]);
                    Punto(rectangulo[0] + rectangulo[2], rectangulo[1]);
                    Punto(rectangulo[0], rectangulo[1] + rectangulo[3]);
                    Punto(rectangulo[0] + rectangulo[2], rectangulo[1] + rectangulo[3]);
                    break;
                case "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*":
                    // Un trazo se cuenta solo si se pinta; el cierre «s», «b» y «b*» no agrega puntos.
                    foreach (var y in trazo)
                    {
                        Rastro(y);
                    }

                    trazo.Clear();
                    break;
                case "n":
                    trazo.Clear();
                    break;
                case "Do":
                    // Una imagen o un formulario ocupa el cuadrado unitario transformado; se toma su borde inferior.
                    Rastro(Math.Min(Aplicar(matriz, 0, 0).Item2, Math.Min(Aplicar(matriz, 1, 0).Item2, Math.Min(Aplicar(matriz, 0, 1).Item2, Aplicar(matriz, 1, 1).Item2))));
                    break;
                case "sh" or "BI":
                    // Un sombreado cubre el área de recorte y una imagen en línea no se mide: se cuenta hasta el borde.
                    Rastro(0);
                    break;
            }
        }

        return masBajo;
    }

    private static readonly double[] Identidad = [1, 0, 0, 1, 0, 0];

    private static double[] Traslacion(double x, double y) => [1, 0, 0, 1, x, y];

    /// <summary>Compone dos matrices PDF: aplica primero <paramref name="a"/> y después <paramref name="b"/>.</summary>
    private static double[] Multiplicar(double[] a, double[] b) =>
    [
        (a[0] * b[0]) + (a[1] * b[2]),
        (a[0] * b[1]) + (a[1] * b[3]),
        (a[2] * b[0]) + (a[3] * b[2]),
        (a[2] * b[1]) + (a[3] * b[3]),
        (a[4] * b[0]) + (a[5] * b[2]) + b[4],
        (a[4] * b[1]) + (a[5] * b[3]) + b[5],
    ];

    private static (double, double) Aplicar(double[] m, double x, double y) => ((m[0] * x) + (m[2] * y) + m[4], (m[1] * x) + (m[3] * y) + m[5]);

    private static double[] Numeros(CSequence operandos, int cantidad)
    {
        var inicio = operandos.Count - cantidad;
        if (inicio < 0)
        {
            throw new InvalidDataException("Faltan operandos en el contenido de la página.");
        }

        var resultado = new double[cantidad];
        for (var i = 0; i < cantidad; i++)
        {
            resultado[i] = Numero(operandos[inicio + i]);
        }

        return resultado;
    }

    private static double Numero(CObject objeto) => objeto switch
    {
        CInteger entero => entero.Value,
        CReal real => real.Value,
        _ => throw new InvalidDataException("Un operando no es numérico."),
    };
}
