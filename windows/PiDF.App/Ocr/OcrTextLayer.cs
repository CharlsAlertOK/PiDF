using PiDF.Pdfium;

namespace PiDF.App.Ocr;

/// <summary>
/// Añade a un PDF escaneado una capa de texto invisible con lo que reconoce el OCR: el
/// documento se puede buscar y seleccionar, y sigue viéndose igual que el escaneo original.
/// </summary>
public static class OcrTextLayer
{
    /// <summary>Resolución de trabajo: suficiente para el OCR y ligera de renderizar.</summary>
    public const int Dpi = 220;

    /// <summary>Resultado de aplicar la capa.</summary>
    /// <param name="Pages">Páginas procesadas.</param>
    /// <param name="Words">Palabras escritas en total.</param>
    public readonly record struct LayerResult(int Pages, int Words);

    /// <summary>
    /// Reconoce cada página entre <paramref name="firstPage"/> y <paramref name="lastPage"/>
    /// (0-based, ambos incluidos) y escribe las palabras encima, invisibles.
    /// </summary>
    /// <returns>El PDF con la capa y el recuento de lo aplicado.</returns>
    public static async Task<(byte[] Content, LayerResult Result)> ApplyAsync(
        byte[] content,
        int firstPage,
        int lastPage,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        using var documento = PdfiumDocument.Load(content, password);

        var from = Math.Clamp(firstPage, 0, documento.PageCount - 1);
        var to = Math.Clamp(lastPage, from, documento.PageCount - 1);

        var pages = 0;
        var words = 0;

        for (var index = from; index <= to; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var pagina = documento.LoadPage(index);

            var width = Math.Max(1, (int)Math.Round(pagina.Width * Dpi / 72.0));
            var height = Math.Max(1, (int)Math.Round(pagina.Height * Dpi / 72.0));

            var buffer = new byte[width * height * 4];
            pagina.RenderPage(buffer, width, height, width * 4);

            var detected = await OcrService
                .RecognizeWordsAsync(buffer, width, height)
                .ConfigureAwait(false);

            var scale = 72.0 / Dpi;

            foreach (var word in detected)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var box = ToPageBox(
                    pagina.Rotation,
                    pagina.Width,
                    pagina.Height,
                    word.Left * scale,
                    word.Top * scale,
                    (word.Left + word.Width) * scale,
                    (word.Top + word.Height) * scale);

                if (PdfPageContent.AddTextInBox(pagina, word.Text, box.Left, box.Bottom, box.Right, box.Top))
                {
                    words++;
                }
            }

            pages++;
        }

        return (documento.SaveBytes(), new LayerResult(pages, words));
    }

    /// <summary>
    /// Pasa una caja medida sobre la imagen renderizada (origen arriba-izquierda) a coordenadas
    /// de la página (origen abajo-izquierda), teniendo en cuenta la rotación de la página.
    /// </summary>
    private static (double Left, double Bottom, double Right, double Top) ToPageBox(
        int rotation,
        double pageWidth,
        double pageHeight,
        double x0,
        double y0,
        double x1,
        double y1)
    {
        var imageWidth = rotation % 2 == 0 ? pageWidth : pageHeight;
        var imageHeight = rotation % 2 == 0 ? pageHeight : pageWidth;

        (double X, double Y) Map(double x, double y) => rotation switch
        {
            1 => (y, x),
            2 => (imageWidth - x, imageHeight - y),
            3 => (imageHeight - y, imageWidth - x),
            _ => (x, imageHeight - y),
        };

        var (ax, ay) = Map(x0, y0);
        var (bx, by) = Map(x1, y1);

        return (Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));
    }
}
