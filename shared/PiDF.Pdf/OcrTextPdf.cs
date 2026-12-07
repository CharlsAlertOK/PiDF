using PiDF.Pdfium;

namespace PiDF.Pdf;

/// <summary>Una página de texto reconocido: tamaño de hoja y renglones.</summary>
public sealed record OcrTextPage(double WidthPoints, double HeightPoints, IReadOnlyList<string> Lines);

/// <summary>
/// Crea un PDF nuevo con el texto reconocido por OCR, sin la imagen. Sirve para convertir
/// fotos o escaneos en un documento de texto que se puede buscar, seleccionar y copiar.
/// </summary>
public static class OcrTextPdf
{
    /// <summary>Margen de la hoja, media pulgada.</summary>
    public const double Margin = 36;

    /// <summary>Crea el documento. Si un texto no cabe en una página, sigue en la siguiente.</summary>
    public static byte[] Create(IReadOnlyList<OcrTextPage> pages, double fontSize = 11)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fontSize, 0);

        using var document = PdfiumDocument.CreateNew();

        if (pages.Count == 0)
        {
            return document.SaveBytes();
        }

        foreach (var page in pages)
        {
            Escribir(document, page, fontSize);
        }

        return document.SaveBytes();
    }

    private static void Escribir(PdfiumDocument document, OcrTextPage page, double fontSize)
    {
        var ancho = Math.Max(144, page.WidthPoints);
        var alto = Math.Max(144, page.HeightPoints);

        var avance = fontSize * 1.35;
        var porPagina = Math.Max(1, (int)((alto - (Margin * 2)) / avance));
        var lineas = page.Lines.Where(linea => !string.IsNullOrWhiteSpace(linea)).ToList();

        if (lineas.Count == 0)
        {
            using var vacia = document.AppendBlankPage(ancho, alto);
            return;
        }

        for (var inicio = 0; inicio < lineas.Count; inicio += porPagina)
        {
            using var hoja = document.AppendBlankPage(ancho, alto);

            var parte = lineas.Skip(inicio).Take(porPagina).ToList();

            for (var index = 0; index < parte.Count; index++)
            {
                var baseY = alto - Margin - (index * avance);
                _ = PdfPageContent.AddLeftAlignedText(hoja, parte[index], Margin, baseY, fontSize);
            }
        }
    }
}
