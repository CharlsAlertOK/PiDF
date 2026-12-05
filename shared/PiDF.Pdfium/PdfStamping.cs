using System.Globalization;

namespace PiDF.Pdfium;

/// <summary>Dónde se escribe el número dentro de la página.</summary>
public enum PageNumberPosition
{
    BottomCenter,
    BottomRight,
    BottomLeft,
    TopCenter,
    TopRight,
    TopLeft,
}

/// <summary>Cómo se dibuja una marca de agua de texto.</summary>
public sealed record WatermarkOptions
{
    /// <summary>Texto que se repite en el centro de la página.</summary>
    public string Text { get; init; } = "BORRADOR";

    public double FontSize { get; init; } = 72;

    /// <summary>Opacidad entre 0 y 1. Con 0,18 el texto se lee sin tapar el contenido.</summary>
    public double Opacity { get; init; } = 0.18;

    public double RotationDegrees { get; init; } = 45;

    public byte Red { get; init; } = 110;

    public byte Green { get; init; } = 110;

    public byte Blue { get; init; } = 110;

    /// <summary>Páginas donde se aplica (0-based). Vacío o nulo significa todas.</summary>
    public IReadOnlyCollection<int>? Pages { get; init; }
}

/// <summary>Cómo se numeran las páginas. <c>{n}</c> es el número y <c>{total}</c> el total.</summary>
public sealed record PageNumberOptions
{
    public string Format { get; init; } = "{n} / {total}";

    public double FontSize { get; init; } = 10;

    /// <summary>Separación desde el borde, en puntos.</summary>
    public double Margin { get; init; } = 28;

    public PageNumberPosition Position { get; init; } = PageNumberPosition.BottomCenter;

    public byte Red { get; init; } = 70;

    public byte Green { get; init; } = 70;

    public byte Blue { get; init; } = 70;

    /// <summary>Primer número que se escribe. Sirve para continuar una numeración.</summary>
    public int StartAt { get; init; } = 1;
}

/// <summary>Zona de una página cuyo contenido se elimina al redactar.</summary>
/// <param name="PageIndex">Página afectada (0-based).</param>
public readonly record struct RedactionArea(
    int PageIndex,
    double Left,
    double Bottom,
    double Right,
    double Top);

/// <summary>
/// Escribe marcas de agua, numeración y redacción sobre un documento existente. Los cambios se
/// hacen sobre una copia: el archivo de origen nunca queda a medias.
/// </summary>
/// <remarks>
/// El contenido nuevo es texto real dentro de la página, así que lo ven todos los lectores y
/// se puede buscar. Las imágenes y las formas no se pueden añadir todavía porque PDFium solo
/// escribe objetos de texto al regenerar el contenido (comprobado con la versión 160); para
/// tapar una zona redactada se usa una anotación rellena, que sí se guarda.
/// </remarks>
public static class PdfStamping
{
    /// <summary>Pone una marca de agua de texto en las páginas indicadas.</summary>
    public static byte[] AddWatermark(byte[] source, WatermarkOptions options, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Text);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.FontSize, 0);

        var alpha = (byte)Math.Clamp(options.Opacity * 255, 0, 255);
        var pages = options.Pages is { Count: > 0 } ? options.Pages : null;

        using var document = PdfiumDocument.Load(source, password);

        for (var index = 0; index < document.PageCount; index++)
        {
            if (pages is not null && !pages.Contains(index))
            {
                continue;
            }

            using var page = document.LoadPage(index);

            // El texto se encoge para que quepa en el ancho útil de la página.
            var fontSize = Math.Min(options.FontSize, page.Width * 0.85 / Math.Max(1, options.Text.Length * 0.5));

            _ = PdfPageContent.AddText(
                page,
                options.Text,
                page.Width / 2,
                page.Height / 2,
                fontSize,
                options.Red,
                options.Green,
                options.Blue,
                alpha,
                options.RotationDegrees);
        }

        return document.SaveBytes();
    }

    /// <summary>Escribe el número de página en el pie (o donde se indique).</summary>
    public static byte[] AddPageNumbers(byte[] source, PageNumberOptions? options = null, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new PageNumberOptions();

        using var document = PdfiumDocument.Load(source, password);
        var total = document.PageCount + options.StartAt - 1;

        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);

            var text = options.Format
                .Replace("{n}", (index + options.StartAt).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{total}", total.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

            var (x, y) = PositionInPage(page, options);

            _ = PdfPageContent.AddText(
                page, text, x, y, options.FontSize, options.Red, options.Green, options.Blue);
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Elimina de verdad el contenido que cae dentro de las zonas indicadas y tapa el hueco con
    /// una anotación opaca. El texto redactado deja de estar en el archivo: se puede comprobar
    /// volviendo a extraerlo.
    /// </summary>
    /// <returns>Cuántos objetos de contenido se eliminaron.</returns>
    public static int Redact(
        byte[] source,
        IReadOnlyList<RedactionArea> areas,
        out byte[] result,
        string? password = null,
        bool paintBlack = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(areas);

        using var document = PdfiumDocument.Load(source, password);

        var removed = 0;
        var filled = 0;

        foreach (var group in areas.GroupBy(area => area.PageIndex))
        {
            if (group.Key < 0 || group.Key >= document.PageCount)
            {
                continue;
            }

            using var page = document.LoadPage(group.Key);

            foreach (var area in group)
            {
                var left = Math.Min(area.Left, area.Right);
                var right = Math.Max(area.Left, area.Right);
                var bottom = Math.Min(area.Bottom, area.Top);
                var top = Math.Max(area.Bottom, area.Top);

                if (right - left < 1 || top - bottom < 1)
                {
                    continue;
                }

                removed += PdfPageContent.RemoveObjectsInArea(page, left, bottom, right, top);

                if (paintBlack && page.AddAnnotation(new PdfAnnotSpec(
                    "Square", left, bottom, right, top, 0, 0, 0, 255, Filled: true)))
                {
                    filled++;
                }
            }
        }

        _ = filled;
        result = document.SaveBytes();
        return removed;
    }

    /// <summary>
    /// Fija las anotaciones y los formularios dentro de la página: dejan de poder editarse y se
    /// ven igual en cualquier lector.
    /// </summary>
    /// <returns>Cuántas páginas se aplanaron correctamente.</returns>
    public static int FlattenForm(byte[] source, out byte[] result, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        var flattened = 0;
        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);
            if (PdfPageContent.FlattenAnnotations(page))
            {
                flattened++;
            }
        }

        result = document.SaveBytes();
        return flattened;
    }

    private static (double X, double Y) PositionInPage(PdfiumPage page, PageNumberOptions options)
    {
        var margin = options.Margin;
        var halfText = options.FontSize * 0.5 * options.Format.Length / 2;

        return options.Position switch
        {
            PageNumberPosition.BottomRight => (page.Width - margin - halfText, margin),
            PageNumberPosition.BottomLeft => (margin + halfText, margin),
            PageNumberPosition.TopCenter => (page.Width / 2, page.Height - margin),
            PageNumberPosition.TopRight => (page.Width - margin - halfText, page.Height - margin),
            PageNumberPosition.TopLeft => (margin + halfText, page.Height - margin),
            _ => (page.Width / 2, margin),
        };
    }
}
