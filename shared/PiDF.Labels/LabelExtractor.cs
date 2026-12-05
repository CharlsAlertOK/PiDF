using PiDF.Pdfium;

namespace PiDF.Labels;

/// <summary>Qué se hace con la página resultante al recortar una etiqueta.</summary>
public enum LabelCropMode
{
    /// <summary>La página resultante mide exactamente el tamaño de etiqueta (recomendado para imprimir).</summary>
    ExactLabelSize,

    /// <summary>Se recorta pero se conserva la escala original del contenido.</summary>
    KeepOriginalScale,
}

/// <summary>Opciones de exportación de etiquetas.</summary>
public sealed class LabelExportOptions
{
    /// <summary>Tamaño de la etiqueta de destino.</summary>
    public LabelSize LabelSize { get; set; } = LabelSize.FourBySix;

    public LabelCropMode CropMode { get; set; } = LabelCropMode.ExactLabelSize;

    /// <summary>Contraseña del documento de origen, si la tiene.</summary>
    public string? Password { get; set; }

    /// <summary>
    /// Gira el contenido 90° cuando el recorte está apaisado y la etiqueta es
    /// vertical (o al contrario). Así la página resultante siempre tiene el tamaño
    /// configurado y la etiqueta sale derecha al imprimir, sin girar el papel.
    /// </summary>
    public bool RotateToFitLabel { get; set; } = true;

    /// <summary>Resolución del PNG cuando se exporta como imagen.</summary>
    public double PngDpi { get; set; } = 300;
}

/// <summary>
/// Extrae las etiquetas detectadas a uno o varios documentos PDF, conservando el
/// contenido en formato vectorial (no se rasteriza).
/// </summary>
public static class LabelExtractor
{
    /// <summary>
    /// Crea un PDF con una página por etiqueta, en el orden recibido y con el
    /// tamaño de etiqueta configurado.
    /// </summary>
    public static byte[] CreateDocument(
        byte[] source,
        IReadOnlyList<LabelCandidate> labels,
        LabelExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(labels);

        var settings = options ?? new LabelExportOptions();
        if (labels.Count == 0)
        {
            throw new ArgumentException("No hay etiquetas que exportar.", nameof(labels));
        }

        using var document = PdfiumDocument.Load(source, settings.Password);
        using var destination = PdfiumDocument.CreateNew();

        foreach (var label in labels)
        {
            CopyLabel(document, destination, label, settings);
        }

        return destination.SaveBytes();
    }

    /// <summary>
    /// Crea un PDF independiente por etiqueta. Devuelve los bytes en el mismo
    /// orden que <paramref name="labels"/>.
    /// </summary>
    public static IReadOnlyList<byte[]> CreateSeparateDocuments(
        byte[] source,
        IReadOnlyList<LabelCandidate> labels,
        LabelExportOptions? options = null)
    {
        var result = new List<byte[]>(labels.Count);
        foreach (var label in labels)
        {
            result.Add(CreateDocument(source, [label], options));
        }

        return result;
    }

    /// <summary>
    /// Recorta una página a la zona indicada y devuelve un PDF de una sola página con
    /// ese recorte, sin rasterizar y a escala 1:1. El rectángulo se mide como se ve en
    /// pantalla (origen arriba a la izquierda).
    /// </summary>
    public static byte[] CropPage(byte[] source, int pageIndex, PdfRect rect, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (rect.Width < 1 || rect.Height < 1)
        {
            throw new ArgumentException("La zona que se quiere recortar es demasiado pequeña.", nameof(rect));
        }

        var candidate = new LabelCandidate
        {
            PageIndex = pageIndex,
            CropRect = rect,
            InkRect = rect,
            Kind = LabelDetectionKind.Content,
            Confidence = 1,
            InkCoverage = 1,
        };

        return CreateDocument(
            source,
            [candidate],
            new LabelExportOptions
            {
                CropMode = LabelCropMode.KeepOriginalScale,
                Password = password,
            });
    }

    private static void CopyLabel(
        PdfiumDocument source,
        PdfiumDocument destination,
        LabelCandidate label,
        LabelExportOptions options)
    {
        double mediaWidth;
        double mediaHeight;
        double mediaLeft;
        double mediaBottom;
        int rotation;

        using (var sourcePage = source.LoadPage(label.PageIndex))
        {
            var (left, bottom, right, top) = sourcePage.MediaBox;
            mediaWidth = right - left;
            mediaHeight = top - bottom;
            mediaLeft = left;
            mediaBottom = bottom;
            rotation = sourcePage.Rotation;
        }

        var displayedWidth = rotation % 2 == 0 ? mediaWidth : mediaHeight;
        var displayedHeight = rotation % 2 == 0 ? mediaHeight : mediaWidth;

        var (boxLeft, boxBottom, boxRight, boxTop) = MapToPdfSpace(
            label.CropRect,
            displayedWidth,
            displayedHeight,
            mediaWidth,
            mediaHeight,
            mediaLeft,
            mediaBottom,
            rotation);

        if (boxRight <= boxLeft || boxTop <= boxBottom)
        {
            return;
        }

        destination.ImportPages(source, [label.PageIndex]);
        using var page = destination.LoadPage(destination.PageCount - 1);

        // Se elimina la rotación porque el recorte ya se calculó en el espacio
        // que ve el usuario.
        page.Rotation = 0;

        var width = boxRight - boxLeft;
        var height = boxTop - boxBottom;

        if (options.CropMode == LabelCropMode.ExactLabelSize)
        {
            var targetWidth = options.LabelSize.WidthPoints;
            var targetHeight = options.LabelSize.HeightPoints;

            var mustRotate = options.RotateToFitLabel && (width > height) != (targetWidth > targetHeight);

            if (!mustRotate && !options.RotateToFitLabel && (width > height))
            {
                (targetWidth, targetHeight) = (targetHeight, targetWidth);
            }

            if (mustRotate)
            {
                var scaleX = targetWidth / height;
                var scaleY = targetHeight / width;

                page.TransformContent(
                    0,
                    scaleY,
                    -scaleX,
                    0,
                    scaleX * (boxBottom + height),
                    -scaleY * boxLeft);
            }
            else
            {
                var scaleX = targetWidth / width;
                var scaleY = targetHeight / height;

                page.TransformContent(scaleX, 0, 0, scaleY, -boxLeft * scaleX, -boxBottom * scaleY);
            }

            page.SetMediaBox(0, 0, targetWidth, targetHeight);
            page.SetCropBox(0, 0, targetWidth, targetHeight);
        }
        else
        {
            page.SetMediaBox(boxLeft, boxBottom, boxRight, boxTop);
            page.SetCropBox(boxLeft, boxBottom, boxRight, boxTop);
        }
    }

    /// <summary>
    /// Convierte un rectángulo medido en la página tal y como se muestra (origen
    /// arriba a la izquierda) a coordenadas PDF del espacio sin rotar.
    /// </summary>
    internal static (double Left, double Bottom, double Right, double Top) MapToPdfSpace(
        PdfRect rect,
        double displayedWidth,
        double displayedHeight,
        double mediaWidth,
        double mediaHeight,
        double mediaLeft,
        double mediaBottom,
        int rotation)
    {
        // Cuatro esquinas del rectángulo en el espacio mostrado.
        Span<(double X, double Y)> corners =
        [
            (rect.X, rect.Y),
            (rect.Right, rect.Y),
            (rect.X, rect.Bottom),
            (rect.Right, rect.Bottom),
        ];

        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;

        foreach (var (dx, dy) in corners)
        {
            var (x, y) = rotation switch
            {
                1 => (dy, dx),
                2 => (mediaWidth - dx, dy),
                3 => (mediaWidth - dy, mediaHeight - dx),
                _ => (dx, mediaHeight - dy),
            };

            // PDFium normaliza la caja al cargar la página, pero si el origen no es
            // cero se respeta el desplazamiento del MediaBox.
            x += mediaLeft;
            y += mediaBottom;

            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        _ = displayedWidth;
        _ = displayedHeight;

        return (minX, minY, maxX, maxY);
    }
}
