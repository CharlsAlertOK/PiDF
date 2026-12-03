using PiDF.Pdfium.Interop;

namespace PiDF.Pdfium;

/// <summary>
/// Capa de texto de una página del motor. Se usa para extraer el texto y los
/// recuadros de cada carácter; después conviene quedarse con el
/// <see cref="PdfTextLayout"/> resultante, que ya no depende del motor.
/// </summary>
public sealed unsafe class PdfTextPage : IDisposable
{
    private readonly PdfiumPage _page;
    private nint _handle;
    private int _disposed;

    private PdfTextPage(PdfiumPage page, nint handle)
    {
        _page = page;
        _handle = handle;
    }

    internal static PdfTextPage Open(PdfiumPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var handle = PdfiumNative.FPDFText_LoadPage(page.Handle);
        return handle == 0
            ? throw new PdfiumException(PdfiumError.Page, "No se pudo leer el texto de la página.")
            : new PdfTextPage(page, handle);
    }

    public int Count
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return PdfiumNative.FPDFText_CountChars(_handle);
        }
    }

    /// <summary>
    /// Extrae el texto completo de la página con sus recuadros. La conversión a
    /// coordenadas de pantalla la hace PDFium, así que la rotación de la página y el
    /// origen del MediaBox quedan resueltos.
    /// </summary>
    public PdfTextLayout CreateLayout()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var count = PdfiumNative.FPDFText_CountChars(_handle);
        if (count <= 0)
        {
            return PdfTextLayout.Empty;
        }

        var text = new char[count];
        var boxes = new PdfTextBox[count];
        var sizes = new double[count];

        var pageWidth = _page.Width;
        var pageHeight = _page.Height;
        var sizeX = Math.Max(1, (int)Math.Round(pageWidth));
        var sizeY = Math.Max(1, (int)Math.Round(pageHeight));
        var scaleX = pageWidth / sizeX;
        var scaleY = pageHeight / sizeY;

        for (var index = 0; index < count; index++)
        {
            text[index] = ToChar(PdfiumNative.FPDFText_GetUnicode(_handle, index));
            sizes[index] = PdfiumNative.FPDFText_GetFontSize(_handle, index);

            if (!PdfiumNative.FPDFText_GetCharBox(_handle, index, out var left, out var right, out var bottom, out var top))
            {
                continue;
            }

            var (x1, y1) = ToDevice(left, top, sizeX, sizeY, scaleX, scaleY);
            var (x2, y2) = ToDevice(right, bottom, sizeX, sizeY, scaleX, scaleY);

            boxes[index] = new PdfTextBox(
                Math.Min(x1, x2),
                Math.Min(y1, y2),
                Math.Max(x1, x2),
                Math.Max(y1, y2));
        }

        return new PdfTextLayout(new string(text), boxes, sizes);
    }

    private (double X, double Y) ToDevice(
        double pageX,
        double pageY,
        int sizeX,
        int sizeY,
        double scaleX,
        double scaleY)
    {
        if (!PdfiumNative.FPDF_PageToDevice(
                _page.Handle,
                0,
                0,
                sizeX,
                sizeY,
                0,
                pageX,
                pageY,
                out var deviceX,
                out var deviceY))
        {
            return (pageX, pageY);
        }

        return (deviceX * scaleX, deviceY * scaleY);
    }

    private static char ToChar(uint codePoint)
    {
        // PDFium entrega una unidad UTF-16 por índice; los saltos de línea se
        // normalizan a \n manteniendo la correspondencia con los recuadros.
        if (codePoint is '\r' or 0)
        {
            return codePoint == 0 ? '\0' : '\n';
        }

        return codePoint <= char.MaxValue ? (char)codePoint : '\uFFFD';
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_handle != 0)
        {
            PdfiumNative.FPDFText_ClosePage(_handle);
            _handle = 0;
        }
    }
}
