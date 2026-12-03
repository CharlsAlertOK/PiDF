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

    /// <summary>Caja de medios en coordenadas PDF (origen abajo a la izquierda).</summary>
    public (double Left, double Bottom, double Right, double Top) MediaBox
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);

            return PdfiumNative.FPDFPage_GetMediaBox(_page, out var left, out var bottom, out var right, out var top)
                ? (left, bottom, right, top)
                : (0, 0, Width, Height);
        }
    }

    /// <summary>Define la caja de medios (tamaño y origen de la página).</summary>
    public void SetMediaBox(double left, double bottom, double right, double top)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(right, left);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(top, bottom);
        PdfiumNative.FPDFPage_SetMediaBox(_page, (float)left, (float)bottom, (float)right, (float)top);
    }

    /// <summary>Define la caja de recorte (lo que se ve y se imprime).</summary>
    public void SetCropBox(double left, double bottom, double right, double top)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(right, left);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(top, bottom);
        PdfiumNative.FPDFPage_SetCropBox(_page, (float)left, (float)bottom, (float)right, (float)top);
    }

    /// <summary>Rotación de la página en cuartos de vuelta (0 a 3).</summary>
    public int Rotation
    {
        get => PdfiumNative.FPDFPage_GetRotation(_page);
        set => PdfiumNative.FPDFPage_SetRotation(_page, value % 4);
    }

    /// <summary>Identificador nativo de la página. Solo para la capa de interop.</summary>
    internal nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return _page;
        }
    }

    /// <summary>Abre la capa de texto de esta página para extraer su contenido.</summary>
    public PdfTextPage OpenText() => PdfTextPage.Open(this);

    /// <summary>
    /// Aplica una transformación afín a todo el contenido de la página (objetos y anotaciones).
    /// Es la base para reescalar una página sin rasterizarla.
    /// </summary>
    public void TransformContent(double a, double b, double c, double d, double e, double f)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var count = PdfiumNative.FPDFPage_CountObjects(_page);
        for (var index = 0; index < count; index++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(_page, index);
            if (pageObject != 0)
            {
                PdfiumNative.FPDFPageObj_Transform(pageObject, a, b, c, d, e, f);
            }
        }

        _ = PdfiumNative.FPDFPage_GenerateContent(_page);
    }

    /// <summary>
    /// Transforma también las anotaciones. Debe llamarse por separado porque
    /// <c>FPDFPage_TransformAnnots</c> provoca un fallo interno de PDFium en algunas
    /// páginas sin anotaciones (comprobado con la versión 160.0.8193).
    /// </summary>
    public void TransformAnnotations(double a, double b, double c, double d, double e, double f)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        PdfiumNative.FPDFPage_TransformAnnots(_page, a, b, c, d, e, f);
    }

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
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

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

    /// <summary>
    /// Renderiza la página completa en escala de grises (1 byte por píxel).
    /// Es el formato que usa el análisis de contenido (detección de etiquetas).
    /// </summary>
    public void RenderGray(Span<byte> destination, int pixelWidth, int pixelHeight, int stride)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelHeight);

        if (stride < pixelWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), "El paso debe cubrir al menos un píxel por columna.");
        }

        if (destination.Length < (long)stride * pixelHeight)
        {
            throw new ArgumentException("El búfer es más pequeño de lo que indican las dimensiones.", nameof(destination));
        }

        fixed (byte* pointer = destination)
        {
            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(
                pixelWidth,
                pixelHeight,
                PdfiumNative.FPDFBitmap_Gray,
                (nint)pointer,
                stride);

            if (bitmap == 0)
            {
                throw new PdfiumException(PdfiumError.Internal, "No se pudo crear el mapa de bits en gris.");
            }

            try
            {
                PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, pixelWidth, pixelHeight, 0xFFFFFFFF);

                var matrix = new FsMatrix
                {
                    A = (float)(pixelWidth / Width),
                    B = 0,
                    C = 0,
                    D = (float)(pixelHeight / Height),
                    E = 0,
                    F = 0,
                };

                var clipping = new FsRectF
                {
                    Left = 0,
                    Top = 0,
                    Right = pixelWidth,
                    Bottom = pixelHeight,
                };

                PdfiumNative.FPDF_RenderPageBitmapWithMatrix(
                    bitmap,
                    _page,
                    in matrix,
                    in clipping,
                    (int)PdfRenderOptions.Annotations);
            }
            finally
            {
                PdfiumNative.FPDFBitmap_Destroy(bitmap);
            }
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
