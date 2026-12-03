namespace PiDF.Labels;

/// <summary>
/// Mapa de tinta de una página renderizada: qué píxeles tienen contenido y sus
/// proyecciones por fila y columna. Es la base del análisis de maquetación.
/// </summary>
internal sealed class InkMap
{
    private const double BlankRowRatio = 0.004;

    private readonly bool[] _ink;

    private InkMap(int width, int height, bool[] ink, int[] rowInk, int[] columnInk)
    {
        Width = width;
        Height = height;
        _ink = ink;
        RowInk = rowInk;
        ColumnInk = columnInk;
        RowBlankLimit = Math.Max(1, (int)(width * BlankRowRatio));
        ColumnBlankLimit = Math.Max(1, (int)(height * BlankRowRatio));
    }

    public int Width { get; }

    public int Height { get; }

    public int[] RowInk { get; }

    public int[] ColumnInk { get; }

    public int RowBlankLimit { get; }

    public int ColumnBlankLimit { get; }

    public int TotalInk { get; private init; }

    public static InkMap Build(ReadOnlySpan<byte> gray, int width, int height, int stride, byte threshold)
    {
        var ink = new bool[width * height];
        var rowInk = new int[height];
        var columnInk = new int[width];
        var total = 0;

        for (var y = 0; y < height; y++)
        {
            var row = gray.Slice(y * stride, width);
            var offset = y * width;
            var count = 0;

            for (var x = 0; x < width; x++)
            {
                if (row[x] < threshold)
                {
                    ink[offset + x] = true;
                    columnInk[x]++;
                    count++;
                }
            }

            rowInk[y] = count;
            total += count;
        }

        return new InkMap(width, height, ink, rowInk, columnInk) { TotalInk = total };
    }

    public bool IsRowBlank(int y) => RowInk[y] <= RowBlankLimit;

    public bool IsColumnBlank(int x) => ColumnInk[x] <= ColumnBlankLimit;

    /// <summary>Límites del contenido dentro de una región (coordenadas de píxel, fin exclusivo).</summary>
    public PdfRect? BoundingBox(int left, int top, int right, int bottom)
    {
        left = Math.Max(0, left);
        top = Math.Max(0, top);
        right = Math.Min(Width, right);
        bottom = Math.Min(Height, bottom);

        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = -1;
        var maxY = -1;

        for (var y = top; y < bottom; y++)
        {
            if (RowInk[y] == 0)
            {
                continue;
            }

            var offset = y * Width;
            for (var x = left; x < right; x++)
            {
                if (!_ink[offset + x])
                {
                    continue;
                }

                if (x < minX)
                {
                    minX = x;
                }

                if (x > maxX)
                {
                    maxX = x;
                }

                if (y < minY)
                {
                    minY = y;
                }

                maxY = y;
            }
        }

        return maxX < 0
            ? null
            : PdfRect.FromBounds(minX, minY, maxX + 1, maxY + 1);
    }

    /// <summary>Comprueba si un píxel tiene tinta.</summary>
    public bool HasInk(int x, int y)
        => x >= 0 && y >= 0 && x < Width && y < Height && _ink[(y * Width) + x];

    /// <summary>Cuenta los píxeles con tinta de una región.</summary>
    public int CountInk(int left, int top, int right, int bottom)
    {
        left = Math.Max(0, left);
        top = Math.Max(0, top);
        right = Math.Min(Width, right);
        bottom = Math.Min(Height, bottom);

        var count = 0;
        for (var y = top; y < bottom; y++)
        {
            if (RowInk[y] == 0)
            {
                continue;
            }

            var offset = y * Width;
            for (var x = left; x < right; x++)
            {
                if (_ink[offset + x])
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Proporción de píxeles en blanco en el borde interior de una región. Un valor
    /// alto indica que el contenido termina antes del borde, como en una etiqueta.
    /// </summary>
    public double BorderBlankRatio(int left, int top, int right, int bottom, int ring = 3)
    {
        left = Math.Max(0, left + ring);
        top = Math.Max(0, top + ring);
        right = Math.Min(Width, right - ring);
        bottom = Math.Min(Height, bottom - ring);

        if (right <= left || bottom <= top)
        {
            return 0;
        }

        var ink = 0;
        var total = 0;

        for (var y = top; y < bottom; y++)
        {
            var offset = y * Width;
            var isEdgeRow = y < top + ring || y >= bottom - ring;

            if (isEdgeRow)
            {
                for (var x = left; x < right; x++)
                {
                    total++;
                    if (_ink[offset + x])
                    {
                        ink++;
                    }
                }
            }
            else
            {
                for (var x = left; x < left + ring; x++)
                {
                    total++;
                    if (_ink[offset + x])
                    {
                        ink++;
                    }
                }

                for (var x = Math.Max(left, right - ring); x < right; x++)
                {
                    total++;
                    if (_ink[offset + x])
                    {
                        ink++;
                    }
                }
            }
        }

        return total == 0 ? 0 : 1 - ((double)ink / total);
    }

    /// <summary>
    /// Divide un eje en bloques de contenido, usando como separación las zonas en
    /// blanco de al menos <paramref name="minimumGap"/> píxeles.
    /// </summary>
    public static List<(int Start, int End)> ContentBands(Func<int, bool> isBlank, int length, int minimumGap)
    {
        var bands = new List<(int Start, int End)>();
        int? start = null;
        var blankRun = 0;
        var lastContent = -1;

        for (var index = 0; index < length; index++)
        {
            if (isBlank(index))
            {
                blankRun++;
                continue;
            }

            if (start is null)
            {
                start = index;
            }
            else if (blankRun >= minimumGap)
            {
                bands.Add((start.Value, lastContent + 1));
                start = index;
            }

            blankRun = 0;
            lastContent = index;
        }

        if (start is not null)
        {
            bands.Add((start.Value, lastContent + 1));
        }

        return bands;
    }
}
