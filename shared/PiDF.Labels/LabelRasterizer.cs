using PiDF.Core.Imaging;
using PiDF.Pdfium;

namespace PiDF.Labels;

/// <summary>Exporta etiquetas como imágenes PNG (útil para enviar o incrustar).</summary>
public static class LabelRasterizer
{
    /// <summary>Renderiza la primera página del PDF indicado a PNG.</summary>
    public static void ExportPng(byte[] pdf, string outputPath, double dpi = 300, string? password = null)
    {
        using var document = PdfiumDocument.Load(pdf, password);
        using var page = document.LoadPage(0);

        var width = Math.Max(1, (int)Math.Ceiling(page.Width / 72 * dpi));
        var height = Math.Max(1, (int)Math.Ceiling(page.Height / 72 * dpi));
        var stride = width * 4;
        var pixels = new byte[stride * height];

        page.RenderPage(pixels, width, height, stride);
        PngWriter.WriteFromBgra(outputPath, pixels, width, height, stride);
    }

    /// <summary>Renderiza todas las páginas del PDF a PNG, con el prefijo indicado.</summary>
    public static IReadOnlyList<string> ExportAllPng(
        byte[] pdf,
        string directory,
        string filePrefix,
        double dpi = 300,
        string? password = null)
    {
        Directory.CreateDirectory(directory);

        using var document = PdfiumDocument.Load(pdf, password);
        var paths = new List<string>(document.PageCount);

        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);

            var width = Math.Max(1, (int)Math.Ceiling(page.Width / 72 * dpi));
            var height = Math.Max(1, (int)Math.Ceiling(page.Height / 72 * dpi));
            var stride = width * 4;
            var pixels = new byte[stride * height];

            page.RenderPage(pixels, width, height, stride);

            var suffix = document.PageCount == 1 ? string.Empty : $"-{index + 1:000}";
            var path = Path.Combine(directory, $"{filePrefix}{suffix}.png");
            PngWriter.WriteFromBgra(path, pixels, width, height, stride);
            paths.Add(path);
        }

        return paths;
    }

    /// <summary>Renderiza una región concreta de una página a PNG (vista previa del recorte).</summary>
    public static byte[] RenderRegionPng(
        PdfiumDocument document,
        LabelCandidate candidate,
        double dpi,
        string? password = null)
    {
        _ = password;
        using var page = document.LoadPage(candidate.PageIndex);

        var scale = dpi / 72.0;
        var pageWidth = Math.Max(1, (int)Math.Ceiling(page.Width * scale));
        var pageHeight = Math.Max(1, (int)Math.Ceiling(page.Height * scale));

        var width = Math.Max(1, (int)Math.Ceiling(candidate.CropRect.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(candidate.CropRect.Height * scale));
        var offsetX = (int)Math.Round(candidate.CropRect.X * scale);
        var offsetY = (int)Math.Round(candidate.CropRect.Y * scale);

        var stride = width * 4;
        var pixels = new byte[stride * height];

        // Solo se rasteriza la región pedida: rápido incluso en páginas grandes.
        page.RenderTile(pixels, width, height, stride, pageWidth, pageHeight, offsetX, offsetY);

        using var stream = new MemoryStream();
        PngWriter.WriteFromBgra(stream, pixels, width, height, stride);
        return stream.ToArray();
    }
}
