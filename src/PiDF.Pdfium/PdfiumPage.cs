using PiDF.Pdfium.Interop;
namespace PiDF.Pdfium;

/// <summary>Página cargada del motor. Se usa para consultar tamaño y renderizar regiones.</summary>
public sealed unsafe class PdfiumPage : IDisposable
{
    private nint _page;
    private int _disposed;

    internal PdfiumPage(nint page, int index)
    {
        _page = page;
        Index = index;
    }

    public int Index { get; }

    /// <summary>Ancho en puntos PDF.</summary>
    public double Width => PdfiumNative.FPDF_GetPageWidth(_page);

    /// <summary>Alto en puntos PDF.</summary>
    public double Height => PdfiumNative.FPDF_GetPageHeight(_page);

    /// <summary>
    /// Renderiza la página completa en un búfer BGRA de 32 bits ya asignado por el llamador.
    /// </summary>
    public void RenderPage(
        void* destination,
        int pixelWidth,
        int pixelHeight,
        int stride,
        PdfRenderOptions options = PdfRenderOptions.Default)
        => RenderTile(destination, pixelWidth, pixelHeight, stride, pixelWidth, pixelHeight, 0, 0, options);

    /// <summary>Variante segura de <see cref="RenderPage(void*, int, int, int, PdfRenderOptions)"/>.</summary>
    public void RenderPage(
        Span<byte> destination,
        int pixelWidth,
        int pixelHeight,
        int stride,
        PdfRenderOptions options = PdfRenderOptions.Default)
    {
        fixed (byte* pointer = destination)
        {
            RenderPage(pointer, pixelWidth, pixelHeight, stride, options);
        }
    }

    /// <summary>
    /// Renderiza una región (tesela) de la página.
    /// </summary>
    /// <param name="destination">Búfer BGRA de destino.</param>
    /// <param name="tileWidth">Ancho del búfer en píxeles.</param>
    /// <param name="tileHeight">Alto del búfer en píxeles.</param>
    /// <param name="stride">Bytes por fila del búfer.</param>
    /// <param name="pageDeviceWidth">
    /// Ancho de la página completa a la escala deseada. Debe ser el mismo para todas las teselas
    /// de una misma vista; de lo contrario aparecerán costuras de un píxel.
    /// </param>
    /// <param name="pageDeviceHeight">Alto de la página completa a la escala deseada.</param>
    /// <param name="tileX">Coordenada X de la tesela dentro de la página en píxeles de dispositivo.</param>
    /// <param name="tileY">Coordenada Y de la tesela dentro de la página en píxeles de dispositivo.</param>
    public void RenderTile(
        void* destination,
        int tileWidth,
        int tileHeight,
        int stride,
        int pageDeviceWidth,
        int pageDeviceHeight,
        int tileX,
        int tileY,
        PdfRenderOptions options = PdfRenderOptions.Default)
    {        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (destination is null)
        {
            throw new ArgumentNullException(nameof(destination));
        }

        if (tileWidth <= 0 || tileHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tileWidth), "Las dimensiones deben ser positivas.");
        }

        if (stride < tileWidth * 4)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), "El paso debe cubrir al menos un píxel BGRA por columna.");
        }

        if (pageDeviceWidth <= 0 || pageDeviceHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageDeviceWidth), "El tamaño de página debe ser positivo.");
        }

        var bitmap = PdfiumNative.FPDFBitmap_CreateEx(
            tileWidth,
            tileHeight,
            PdfiumNative.FPDFBitmap_BGRA,
            (nint)destination,
            stride);

        if (bitmap == 0)
        {
            throw new PdfiumException(PdfiumError.Internal, "No se pudo crear el mapa de bits de destino.");
        }

        try
        {
            // Fondo blanco opaco: PDFium no pinta el papel.
            PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, tileWidth, tileHeight, 0xFFFFFFFF);

            // PDFium entrega el espacio de página con el origen arriba a la izquierda,
            // así que la matriz solo escala y desplaza la tesela.
            var scaleX = pageDeviceWidth / Width;
            var scaleY = pageDeviceHeight / Height;

            var matrix = new FsMatrix
            {
                A = (float)scaleX,
                B = 0,
                C = 0,
                D = (float)scaleY,
                E = -tileX,
                F = -tileY,
            };

            var clipping = new FsRectF
            {
                Left = 0,
                Top = 0,
                Right = tileWidth,
                Bottom = tileHeight,
            };

            PdfiumNative.FPDF_RenderPageBitmapWithMatrix(
                bitmap,
                _page,
                in matrix,
                in clipping,
                (int)options);
        }
        finally
        {
            PdfiumNative.FPDFBitmap_Destroy(bitmap);
        }
    }

    /// <summary>Variante segura de <see cref="RenderTile"/>.</summary>
    public void RenderTile(
        Span<byte> destination,
        int tileWidth,
        int tileHeight,
        int stride,
        int pageDeviceWidth,
        int pageDeviceHeight,
        int tileX,
        int tileY,
        PdfRenderOptions options = PdfRenderOptions.Default)
    {
        fixed (byte* pointer = destination)
        {
            RenderTile(
                pointer,
                tileWidth,
                tileHeight,
                stride,
                pageDeviceWidth,
                pageDeviceHeight,
                tileX,
                tileY,
                options);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_page != 0)
        {
            PdfiumNative.FPDF_ClosePage(_page);
            _page = 0;
        }
    }
}
