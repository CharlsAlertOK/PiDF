namespace PiDF.Pdfium;

/// <summary>
/// Texto de una página ya extraído: caracteres, sus recuadros en el espacio de
/// pantalla y utilidades de selección y búsqueda. Es inmutable, así que se puede
/// compartir entre hilos y sobrevive a que se cierre la página del motor.
/// </summary>
/// <remarks>
/// Los recuadros están en puntos PDF con origen arriba a la izquierda, es decir, en
/// el mismo espacio en el que se dibuja la página ya rotada.
/// </remarks>
public sealed class PdfTextLayout
{
    private readonly PdfTextBox[] _boxes;
    private readonly double[] _fontSizes;

    internal PdfTextLayout(string text, PdfTextBox[] boxes, double[] fontSizes)
    {
        Text = text;
        _boxes = boxes;
        _fontSizes = fontSizes;
    }

    /// <summary>Texto completo de la página, con los saltos de línea como <c>\n</c>.</summary>
    public string Text { get; }

    public int Count => _boxes.Length;

    public static PdfTextLayout Empty { get; } = new(string.Empty, [], []);

    public PdfTextBox BoxAt(int index) => index >= 0 && index < _boxes.Length ? _boxes[index] : default;

    public double FontSizeAt(int index) => index >= 0 && index < _fontSizes.Length ? _fontSizes[index] : 0;

    public string GetText(int start, int length)
    {
        start = Math.Clamp(start, 0, Text.Length);
        length = Math.Clamp(length, 0, Text.Length - start);
        return length == 0 ? string.Empty : Text.Substring(start, length);
    }

    /// <summary>
    /// Índice del carácter más cercano al punto indicado. Devuelve -1 si el punto está
    /// demasiado lejos del texto o si la página no tiene texto.
    /// </summary>
    public int IndexAt(double x, double y, double tolerance = 6)
    {
        if (_boxes.Length == 0)
        {
            return -1;
        }

        var inside = -1;
        var insideDistance = double.MaxValue;
        var nearest = -1;
        var nearestScore = double.MaxValue;

        for (var index = 0; index < _boxes.Length; index++)
        {
            var box = _boxes[index];
            if (box.IsEmpty)
            {
                continue;
            }

            var dx = box.DistanceX(x);
            var dy = box.DistanceY(y);

            if (dx == 0 && dy == 0)
            {
                // Varios recuadros pueden solaparse (kerning, superíndices): gana el más centrado.
                var distance = Math.Abs(box.CenterX - x);
                if (distance < insideDistance)
                {
                    insideDistance = distance;
                    inside = index;
                }

                continue;
            }

            // La cercanía vertical pesa más: decide en qué línea cae el punto.
            var score = (dy * 6) + dx;
            if (score < nearestScore)
            {
                nearestScore = score;
                nearest = index;
            }
        }

        if (inside >= 0)
        {
            return inside;
        }

        return nearestScore <= Math.Max(24, tolerance * 6) ? nearest : -1;
    }

    /// <summary>Palabra que contiene el carácter indicado.</summary>
    public PdfTextMatch WordAt(int index)
    {
        if (index < 0 || index >= Text.Length)
        {
            return new PdfTextMatch(0, 0);
        }

        if (!IsWordCharacter(Text[index]))
        {
            return new PdfTextMatch(index, 1);
        }

        var start = index;
        while (start > 0 && IsWordCharacter(Text[start - 1]))
        {
            start--;
        }

        var end = index + 1;
        while (end < Text.Length && IsWordCharacter(Text[end]))
        {
            end++;
        }

        return new PdfTextMatch(start, end - start);
    }

    /// <summary>Línea que contiene el carácter indicado, sin el salto de línea.</summary>
    public PdfTextMatch LineAt(int index)
    {
        if (index < 0 || index >= Text.Length)
        {
            return new PdfTextMatch(0, 0);
        }

        var start = index;
        while (start > 0 && Text[start - 1] != '\n' && Text[start - 1] != '\r')
        {
            start--;
        }

        var end = index;
        while (end < Text.Length && Text[end] != '\n' && Text[end] != '\r')
        {
            end++;
        }

        return new PdfTextMatch(start, end - start);
    }

    /// <summary>
    /// Recuadros que cubren un rango de texto, unidos por líneas para que la
    /// selección se dibuje sin huecos entre letras.
    /// </summary>
    public IReadOnlyList<PdfTextBox> Rectangles(int start, int length)    {
        start = Math.Clamp(start, 0, Text.Length);
        var end = Math.Clamp(start + length, start, Text.Length);

        if (end <= start)
        {
            return [];
        }

        var result = new List<PdfTextBox>();
        var run = default(PdfTextBox);
        var hasRun = false;

        for (var index = start; index < end; index++)
        {
            if (Text[index] is '\n' or '\r')
            {
                continue;
            }

            var box = _boxes[index];
            if (box.IsEmpty)
            {
                continue;
            }

            if (hasRun && CanJoin(run, box, _fontSizes[index]))
            {
                run = run.Union(box);
            }
            else
            {
                if (hasRun)
                {
                    result.Add(run);
                }

                run = box;
                hasRun = true;
            }
        }

        if (hasRun)
        {
            result.Add(run);
        }

        return result;
    }

    /// <summary>
    /// Como <see cref="Rectangles"/>, pero con todas las cajas de un mismo renglón a la misma
    /// altura: así subrayar dos trozos de la misma línea no deja escalones.
    /// </summary>
    public IReadOnlyList<PdfTextBox> RectanglesByLine(int start, int length)
    {
        var seleccionadas = Rectangles(start, length);
        if (seleccionadas.Count == 0)
        {
            return seleccionadas;
        }

        var resultado = new List<PdfTextBox>(seleccionadas.Count);

        foreach (var caja in seleccionadas)
        {
            var banda = Math.Max(2, caja.Height * 0.5);
            var arriba = caja.Top;
            var bases = new List<double>();

            foreach (var otra in _boxes)
            {
                if (otra.IsEmpty || Math.Abs(otra.CenterY - caja.CenterY) > banda)
                {
                    continue;
                }

                arriba = Math.Min(arriba, otra.Top);
                bases.Add(otra.Bottom);
            }

            var abajo = bases.Count > 0 ? BaseMasRepetida(bases) : caja.Bottom;
            resultado.Add(new PdfTextBox(caja.Left, arriba, caja.Right, Math.Max(abajo, arriba + 1)));
        }

        return resultado;
    }

    /// <summary>
    /// Base del renglón: el borde inferior más repetido. Se usa el más repetido y no el más
    /// bajo para que una letra con cola («g», «p») no arrastre la raya hacia abajo.
    /// </summary>
    private static double BaseMasRepetida(List<double> bases)
        => bases
            .GroupBy(valor => Math.Round(valor, 0))
            .OrderByDescending(grupo => grupo.Count())
            .ThenByDescending(grupo => grupo.Key)
            .First()
            .Average();

    /// <summary>Recuadro único que cubre un rango de texto.</summary>
    public PdfTextBox BoundsOf(int start, int length)
    {
        var rectangles = Rectangles(start, length);
        if (rectangles.Count == 0)
        {
            return default;
        }

        var bounds = rectangles[0];
        for (var index = 1; index < rectangles.Count; index++)
        {
            bounds = bounds.Union(rectangles[index]);
        }

        return bounds;
    }

    /// <summary>Busca todas las apariciones del texto indicado.</summary>
    public IReadOnlyList<PdfTextMatch> Find(
        string query,
        bool matchCase = false,
        bool wholeWord = false,
        int from = 0)
    {
        if (string.IsNullOrEmpty(query) || Text.Length < query.Length)
        {
            return [];
        }

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = new List<PdfTextMatch>();
        var position = Math.Clamp(from, 0, Text.Length);

        while (position <= Text.Length - query.Length)
        {
            var found = Text.IndexOf(query, position, comparison);
            if (found < 0)
            {
                break;
            }

            if (!wholeWord || IsWholeWord(found, query.Length))
            {
                matches.Add(new PdfTextMatch(found, query.Length));
            }

            position = found + 1;
        }

        return matches;
    }

    private bool IsWholeWord(int start, int length)
    {
        var before = start > 0 && IsWordCharacter(Text[start - 1]);
        var after = start + length < Text.Length && IsWordCharacter(Text[start + length]);
        return !before && !after;
    }

    private static bool IsWordCharacter(char character)
        => char.IsLetterOrDigit(character) || character is '_' or '\'' or '-';

    private static bool CanJoin(PdfTextBox run, PdfTextBox next, double fontSize)
    {
        var overlap = Math.Min(run.Bottom, next.Bottom) - Math.Max(run.Top, next.Top);
        var minimumHeight = Math.Min(run.Height, next.Height);

        if (minimumHeight <= 0 || overlap < minimumHeight * 0.5)
        {
            return false;
        }

        var gap = next.Left - run.Right;
        var allowedGap = Math.Max(2, (fontSize <= 0 ? 10 : fontSize) * 0.6);

        return gap <= allowedGap && gap > -Math.Max(run.Height, next.Height);
    }
}
