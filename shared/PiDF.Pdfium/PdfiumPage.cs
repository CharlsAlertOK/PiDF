using PiDF.Pdfium.Interop;
namespace PiDF.Pdfium;

/// <summary>PÃ¡gina cargada del motor. Se usa para consultar tamaÃ±o y renderizar regiones.</summary>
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

    /// <summary>Define la caja de medios (tamaÃ±o y origen de la pÃ¡gina).</summary>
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

    /// <summary>RotaciÃ³n de la pÃ¡gina en cuartos de vuelta (0 a 3).</summary>
    public int Rotation
    {
        get => PdfiumNative.FPDFPage_GetRotation(_page);
        set => PdfiumNative.FPDFPage_SetRotation(_page, value % 4);
    }

    /// <summary>Identificador nativo de la pÃ¡gina. Solo para la capa de interop.</summary>
    internal nint Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return _page;
        }
    }

    /// <summary>Abre la capa de texto de esta pÃ¡gina para extraer su contenido.</summary>
    public PdfTextPage OpenText() => PdfTextPage.Open(this);

    /// <summary>
    /// Aplica una transformaciÃ³n afÃ­n a todo el contenido de la pÃ¡gina (objetos y anotaciones).
    /// Es la base para reescalar una pÃ¡gina sin rasterizarla.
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
    /// Transforma tambiÃ©n las anotaciones. Debe llamarse por separado porque
    /// <c>FPDFPage_TransformAnnots</c> provoca un fallo interno de PDFium en algunas
    /// pÃ¡ginas sin anotaciones (comprobado con la versiÃ³n 160.0.8193).
    /// </summary>
    public void TransformAnnotations(double a, double b, double c, double d, double e, double f)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        PdfiumNative.FPDFPage_TransformAnnots(_page, a, b, c, d, e, f);
    }

    /// <summary>
    /// Renderiza la pÃ¡gina completa en un bÃºfer BGRA de 32 bits ya asignado por el llamador.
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
    /// Renderiza una regiÃ³n (tesela) de la pÃ¡gina.
    /// </summary>
    /// <param name="destination">BÃºfer BGRA de destino.</param>
    /// <param name="tileWidth">Ancho del bÃºfer en pÃ­xeles.</param>
    /// <param name="tileHeight">Alto del bÃºfer en pÃ­xeles.</param>
    /// <param name="stride">Bytes por fila del bÃºfer.</param>
    /// <param name="pageDeviceWidth">
    /// Ancho de la pÃ¡gina completa a la escala deseada. Debe ser el mismo para todas las teselas
    /// de una misma vista; de lo contrario aparecerÃ¡n costuras de un pÃ­xel.
    /// </param>
    /// <param name="pageDeviceHeight">Alto de la pÃ¡gina completa a la escala deseada.</param>
    /// <param name="tileX">Coordenada X de la tesela dentro de la pÃ¡gina en pÃ­xeles de dispositivo.</param>
    /// <param name="tileY">Coordenada Y de la tesela dentro de la pÃ¡gina en pÃ­xeles de dispositivo.</param>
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
            throw new ArgumentOutOfRangeException(nameof(stride), "El paso debe cubrir al menos un pÃ­xel BGRA por columna.");
        }

        if (pageDeviceWidth <= 0 || pageDeviceHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageDeviceWidth), "El tamaÃ±o de pÃ¡gina debe ser positivo.");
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

            // PDFium entrega el espacio de pÃ¡gina con el origen arriba a la izquierda,
            // asÃ­ que la matriz solo escala y desplaza la tesela.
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
    /// Renderiza la pÃ¡gina completa en escala de grises (1 byte por pÃ­xel).
    /// Es el formato que usa el anÃ¡lisis de contenido (detecciÃ³n de etiquetas).
    /// </summary>
    public void RenderGray(Span<byte> destination, int pixelWidth, int pixelHeight, int stride)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pixelHeight);

        if (stride < pixelWidth)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), "El paso debe cubrir al menos un pÃ­xel por columna.");
        }

        if (destination.Length < (long)stride * pixelHeight)
        {
            throw new ArgumentException("El bÃºfer es mÃ¡s pequeÃ±o de lo que indican las dimensiones.", nameof(destination));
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

    // --- Anotaciones ----------------------------------------------------------

    /// <summary>CuÃ¡ntas anotaciones tiene la pÃ¡gina.</summary>
    public int AnnotationCount => PdfiumNative.FPDFPage_GetAnnotCount(_page);

    /// <summary>Tipos de PDFium de las anotaciones de la pÃ¡gina, para comprobar quÃ© hay.</summary>
    public IReadOnlyList<int> GetAnnotationSubtypes()
    {
        var total = AnnotationCount;
        var tipos = new List<int>(total);
        for (var i = 0; i < total; i++)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(_page, i);
            if (annot != 0)
            {
                tipos.Add(PdfiumNative.FPDFAnnot_GetSubtype(annot));
            }
        }

        return tipos;
    }

    /// <summary>
    /// Escribe una anotaciÃ³n real en la pÃ¡gina: la verÃ¡ cualquier lector de PDF y se
    /// guarda dentro del archivo al guardarlo.
    /// </summary>
    public bool AddAnnotation(PdfAnnotSpec spec)
    {
        var subtipo = PdfAnnotSpec.SubtypeToPdfium(spec.Subtype);
        if (subtipo < 0)
        {
            return false;
        }

        var annot = PdfiumNative.FPDFPage_CreateAnnot(_page, subtipo);
        if (annot == 0)
        {
            return false;
        }

        var rect = new FsRectF
        {
            Left = (float)spec.Left,
            Top = (float)spec.Top,
            Right = (float)spec.Right,
            Bottom = (float)spec.Bottom,
        };

        _ = PdfiumNative.FPDFAnnot_SetRect(annot, &rect);
        _ = PdfiumNative.FPDFAnnot_SetColor(annot, PdfiumNative.AnnotColor, spec.Red, spec.Green, spec.Blue, spec.Alpha);

        if (spec.Ink is { Count: > 0 } trazo)
        {
            var puntos = new FsPointF[trazo.Count];
            for (var i = 0; i < trazo.Count; i++)
            {
                puntos[i] = new FsPointF { X = (float)trazo[i].X, Y = (float)trazo[i].Y };
            }

            fixed (FsPointF* puntero = puntos)
            {
                _ = PdfiumNative.FPDFAnnot_AddInkStroke(annot, puntero, (nuint)puntos.Length);
            }
        }

        if (!string.IsNullOrWhiteSpace(spec.Contents))
        {
            fixed (char* texto = spec.Contents)
            {
                _ = PdfiumNative.FPDFAnnot_SetStringValue(annot, "Contents", (nint)texto);
            }
        }

        return true;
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

