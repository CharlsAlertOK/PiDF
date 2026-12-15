using System.Runtime.InteropServices;
using PiDF.Pdfium.Interop;
namespace PiDF.Pdfium;

/// <summary>PÃ¡gina cargada del motor. Se usa para consultar tamaÃ±o y renderizar regiones.</summary>
public sealed unsafe class PdfiumPage : IDisposable
{
    private nint _page;
    private int _disposed;

    internal PdfiumPage(nint page, int index, nint document)
    {
        _page = page;
        DocumentHandle = document;
        Index = index;
    }

    public int Index { get; }

    /// <summary>Documento al que pertenece la página. Solo para la capa de contenido.</summary>
    internal nint DocumentHandle { get; }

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

    /// <summary>
    /// Pasa un punto de la pÃ¡gina tal y como se ve (origen arriba a la izquierda, con la
    /// rotaciÃ³n y la caja de recorte ya aplicadas) a coordenadas PDF (origen abajo a la
    /// izquierda), que es donde trabajan los objetos de contenido.
    /// </summary>
    /// <remarks>
    /// La ida la hace PDFium al extraer el texto. Restar la altura no sirve: si la pÃ¡gina
    /// tiene caja de recorte desplazada o estÃ¡ girada, la marca sale unas lÃneas mÃ¡s abajo.
    /// </remarks>
    public (double X, double Y) ViewToPdf(double x, double y)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var width = Width;
        var height = Height;
        var sizeX = Math.Max(1, (int)Math.Round(width));
        var sizeY = Math.Max(1, (int)Math.Round(height));
        var scaleX = width / sizeX;
        var scaleY = height / sizeY;

        try
        {
            if (PdfiumNative.FPDF_DeviceToPage(
                    _page,
                    0,
                    0,
                    sizeX,
                    sizeY,
                    0,
                    (int)Math.Round(x / scaleX),
                    (int)Math.Round(y / scaleY),
                    out var pageX,
                    out var pageY))
            {
                return (pageX, pageY);
            }
        }
        catch (Exception exception) when (exception is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException)
        {
            // Si la biblioteca no trae esta función se sigue con el cálculo simple.
        }

        return (x, height - y);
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
            if (annot == 0)
            {
                continue;
            }

            try
            {
                tipos.Add(PdfiumNative.FPDFAnnot_GetSubtype(annot));
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annot);
            }
        }

        return tipos;
    }

    // --- Formularios ----------------------------------------------------------

    private const int WidgetSubtype = 20;

    /// <summary>
    /// Campos de formulario (AcroForm) que hay en esta página. Se leen del diccionario de
    /// cada widget: las funciones de «form fill» de PDFium necesitan un entorno aparte y
    /// revientan al usarlas sin él.
    /// </summary>
    public IReadOnlyList<PdfFormField> GetFormFields()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var total = AnnotationCount;
        var fields = new List<PdfFormField>();

        for (var index = 0; index < total; index++)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(_page, index);
            if (annot == 0)
            {
                continue;
            }

            try
            {
                if (PdfiumNative.FPDFAnnot_GetSubtype(annot) != WidgetSubtype)
                {
                    continue;
                }

                var name = ReadEntry(annot, "T");
                if (name.Length == 0)
                {
                    continue;
                }

                var kind = KindFromType(ReadEntry(annot, "FT"));
                var value = ReadEntry(annot, "V");

                if (kind == PdfFormFieldKind.CheckBox && value.Length == 0)
                {
                    value = ReadEntry(annot, "AS");
                }

                fields.Add(new PdfFormField(Index, name, kind, value));
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annot);
            }
        }

        return fields;
    }

    /// <summary>
    /// Escribe el valor de un campo por su nombre. Devuelve cuántos widgets se
    /// actualizaron: un mismo campo puede tener varios (una casilla, una opción…).
    /// En las casillas se escribe también el estado de apariencia, que es lo que hace
    /// que se vea marcada.
    /// </summary>
    public int SetFormFieldValue(string name, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var updated = 0;
        var total = AnnotationCount;

        for (var index = 0; index < total; index++)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(_page, index);
            if (annot == 0)
            {
                continue;
            }

            try
            {
                if (PdfiumNative.FPDFAnnot_GetSubtype(annot) != WidgetSubtype)
                {
                    continue;
                }

                if (!string.Equals(ReadEntry(annot, "T"), name, StringComparison.Ordinal))
                {
                    continue;
                }

                var isButton = ReadEntry(annot, "FT") == "Btn";
                var final = isButton ? NormalizeCheckBoxValue(value) : value;

                if (WriteEntry(annot, "V", final))
                {
                    updated++;
                }

                if (isButton)
                {
                    _ = WriteEntry(annot, "AS", final);
                }
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annot);
            }
        }

        return updated;
    }

    /// <summary>«sí», «true», «1» o «x» marcan la casilla; el resto la deja en Off.</summary>
    private static string NormalizeCheckBoxValue(string value)
    {
        var normalized = value.Trim();

        return normalized.ToLowerInvariant() switch
        {
            "1" or "si" or "sí" or "s" or "true" or "verdadero" or "x" or "yes" or "on" or "marcado" => "Yes",
            "" or "0" or "no" or "false" or "falso" or "off" => "Off",
            _ => normalized,
        };
    }

    private static PdfFormFieldKind KindFromType(string type) => type switch
    {
        "Tx" => PdfFormFieldKind.TextField,
        "Btn" => PdfFormFieldKind.CheckBox,
        "Ch" => PdfFormFieldKind.ComboBox,
        "Sig" => PdfFormFieldKind.Signature,
        _ => PdfFormFieldKind.Unknown,
    };

    private static string ReadEntry(nint annot, string key)
    {
        var bytes = PdfiumNative.FPDFAnnot_GetStringValue(annot, key, 0, 0);
        if (bytes <= 2)
        {
            return string.Empty;
        }

        var buffer = (nint)NativeMemory.Alloc(bytes);
        try
        {
            return PdfiumNative.FPDFAnnot_GetStringValue(annot, key, buffer, bytes) == 0
                ? string.Empty
                : Marshal.PtrToStringUni(buffer) ?? string.Empty;
        }
        finally
        {
            NativeMemory.Free((void*)buffer);
        }
    }

    private static bool WriteEntry(nint annot, string key, string value)
    {
        var pointer = Marshal.StringToCoTaskMemUni(value);
        try
        {
            return PdfiumNative.FPDFAnnot_SetStringValue(annot, key, pointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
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

        try
        {
            var rect = new FsRectF
            {
                Left = (float)spec.Left,
                Top = (float)spec.Top,
                Right = (float)spec.Right,
                Bottom = (float)spec.Bottom,
            };

            _ = PdfiumNative.FPDFAnnot_SetRect(annot, &rect);
            _ = PdfiumNative.FPDFAnnot_SetColor(annot, PdfiumNative.AnnotColor, spec.Red, spec.Green, spec.Blue, spec.Alpha);

            if (spec.BorderWidth > 0)
            {
                _ = PdfiumNative.FPDFAnnot_SetBorder(annot, 0, 0, (float)spec.BorderWidth);
            }

            if (spec.Filled)
            {
                _ = PdfiumNative.FPDFAnnot_SetColor(
                    annot, PdfiumNative.AnnotInteriorColor, spec.Red, spec.Green, spec.Blue, spec.Alpha);
            }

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

            if (!string.IsNullOrWhiteSpace(spec.Author))
            {
                fixed (char* autor = spec.Author)
                {
                    // /T es el campo estándar del autor de una anotación: los visores lo muestran
                    // en el panel de comentarios. Es la misma llamada que ya usa /V en los
                    // formularios, que está probada.
                    _ = PdfiumNative.FPDFAnnot_SetStringValue(annot, "T", (nint)autor);
                }
            }

            return true;
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }


    /// <summary>
    /// Lee las anotaciones que hay en la página, con su tipo, caja, color, texto, autor y
    /// trazos. Es lo que necesita la exportación a XFDF.
    /// </summary>
    /// <summary>Mueve la anotación indicada el desplazamiento dado, en puntos del PDF.</summary>
    public unsafe bool MoveAnnotation(int index, double offsetX, double offsetY)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (index < 0 || index >= AnnotationCount)
        {
            return false;
        }

        var annot = PdfiumNative.FPDFPage_GetAnnot(_page, index);
        if (annot == 0)
        {
            return false;
        }

        try
        {
            var rect = new FsRectF();
            if (!PdfiumNative.FPDFAnnot_GetRect(annot, &rect))
            {
                return false;
            }

            rect.Left += (float)offsetX;
            rect.Right += (float)offsetX;
            rect.Top += (float)offsetY;
            rect.Bottom += (float)offsetY;

            var movida = PdfiumNative.FPDFAnnot_SetRect(annot, &rect);

            // En una firma dibujada a mano los trazos se guardan aparte de la caja. Si solo
            // se mueve la caja, se mueve el recuadro y la firma se queda donde estaba.
            MoverTrazosDeTinta(annot, offsetX, offsetY);

            return movida;
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    /// <summary>Desplaza todos los trazos de tinta de una anotación de tipo Ink.</summary>
    private static unsafe void MoverTrazosDeTinta(nint annot, double offsetX, double offsetY)
    {
        var rutas = PdfiumNative.FPDFAnnot_GetInkListCount(annot);
        if (rutas <= 0)
        {
            return;
        }

        var trazos = new List<FsPointF[]>(rutas);

        for (var ruta = 0; ruta < rutas; ruta++)
        {
            var cantidad = PdfiumNative.FPDFAnnot_GetInkListPath(annot, ruta, null, 0);
            if (cantidad == 0)
            {
                continue;
            }

            var puntos = new FsPointF[cantidad];
            fixed (FsPointF* puntero = puntos)
            {
                if (PdfiumNative.FPDFAnnot_GetInkListPath(annot, ruta, puntero, cantidad) == 0)
                {
                    continue;
                }
            }

            for (var i = 0; i < puntos.Length; i++)
            {
                puntos[i].X += (float)offsetX;
                puntos[i].Y += (float)offsetY;
            }

            trazos.Add(puntos);
        }

        if (trazos.Count == 0)
        {
            return;
        }

        // La lista de tinta no se puede modificar en sitio: se reemplaza entera.
        if (!PdfiumNative.FPDFAnnot_RemoveInkList(annot))
        {
            return;
        }

        foreach (var puntos in trazos)
        {
            fixed (FsPointF* puntero = puntos)
            {
                _ = PdfiumNative.FPDFAnnot_AddInkStroke(annot, puntero, (nuint)puntos.Length);
            }
        }
    }

    /// <summary>Cambia el texto (contenido) de una anotación concreta.</summary>
    public bool UpdateAnnotationText(int index, string text)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (index < 0 || index >= AnnotationCount)
        {
            return false;
        }

        var annot = PdfiumNative.FPDFPage_GetAnnot(_page, index);
        if (annot == 0)
        {
            return false;
        }

        try
        {
            fixed (char* contenido = text ?? string.Empty)
            {
                return PdfiumNative.FPDFAnnot_SetStringValue(annot, "Contents", (nint)contenido);
            }
        }
        finally
        {
            PdfiumNative.FPDFPage_CloseAnnot(annot);
        }
    }

    /// <summary>Quita la anotación indicada de la página.</summary>
    public bool RemoveAnnotation(int index)    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (index < 0 || index >= AnnotationCount)
        {
            return false;
        }

        return PdfiumNative.FPDFPage_RemoveAnnot(_page, index);
    }

    /// <summary>
    /// Anotación que cae en un punto (en puntos del PDF, desde arriba), priorizando las
    /// notas y los comentarios, que son las que llevan texto que leer.
    /// </summary>
    public PdfAnnotData? FindAnnotationAt(double x, double y)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var pdfY = Height - y;
        PdfAnnotData? encontrada = null;

        foreach (var anotacion in ReadAnnotations())
        {
            if (x < anotacion.Left || x > anotacion.Right || pdfY < anotacion.Bottom || pdfY > anotacion.Top)
            {
                continue;
            }

            encontrada = anotacion;

            if (anotacion.Subtype is "Text" or "FreeText" && !string.IsNullOrWhiteSpace(anotacion.Contents))
            {
                return anotacion;
            }
        }

        return encontrada;
    }

    /// <summary>Quita la anotación que cae en un punto; devuelve cuántas se quitaron.</summary>
    public bool RemoveAnnotationAt(double x, double y)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var pdfY = Height - y;
        var anotaciones = ReadAnnotations();
        var count = AnnotationCount;

        for (var index = 0; index < anotaciones.Count && index < count; index++)
        {
            var anotacion = anotaciones[index];

            if (x >= anotacion.Left && x <= anotacion.Right && pdfY >= anotacion.Bottom && pdfY <= anotacion.Top)
            {
                return RemoveAnnotation(index);
            }
        }

        return false;
    }

    public IReadOnlyList<PdfAnnotData> ReadAnnotations()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var count = PdfiumNative.FPDFPage_GetAnnotCount(_page);
        var result = new List<PdfAnnotData>(count);

        for (var index = 0; index < count; index++)
        {
            var annot = PdfiumNative.FPDFPage_GetAnnot(_page, index);
            if (annot == 0)
            {
                continue;
            }

            try
            {
                var subtype = PdfiumNative.FPDFAnnot_GetSubtype(annot);

                var rect = new FsRectF();
                _ = PdfiumNative.FPDFAnnot_GetRect(annot, &rect);

                uint red = 0, green = 0, blue = 0, alpha = 255;
                _ = PdfiumNative.FPDFAnnot_GetColor(annot, PdfiumNative.AnnotColor, &red, &green, &blue, &alpha);

                result.Add(new PdfAnnotData(
                    PdfAnnotData.NameFromPdfium(subtype),
                    rect.Left,
                    rect.Bottom,
                    rect.Right,
                    rect.Top,
                    (byte)red,
                    (byte)green,
                    (byte)blue,
                    (byte)alpha,
                    ReadAnnotationText(annot, "Contents"),
                    ReadAnnotationText(annot, "T"),
                    ReadInkStrokes(annot)));
            }
            finally
            {
                PdfiumNative.FPDFPage_CloseAnnot(annot);
            }
        }

        return result;
    }

    private static string? ReadAnnotationText(nint annot, string key)
    {
        var length = PdfiumNative.FPDFAnnot_GetStringValue(annot, key, 0, 0);
        if (length <= 2)
        {
            return null;
        }

        var buffer = new char[length / 2];
        fixed (char* pointer = buffer)
        {
            var copied = PdfiumNative.FPDFAnnot_GetStringValue(annot, key, (nint)pointer, length);
            if (copied <= 2)
            {
                return null;
            }

            var text = new string(buffer, 0, (int)(copied / 2) - 1);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }

    private static List<IReadOnlyList<(double X, double Y)>>? ReadInkStrokes(nint annot)
    {
        var paths = PdfiumNative.FPDFAnnot_GetInkListCount(annot);
        if (paths <= 0)
        {
            return null;
        }

        var strokes = new List<IReadOnlyList<(double X, double Y)>>(paths);
        for (var path = 0; path < paths; path++)
        {
            var points = PdfiumNative.FPDFAnnot_GetInkListPath(annot, path, null, 0);
            if (points == 0)
            {
                continue;
            }

            var buffer = new FsPointF[points];
            fixed (FsPointF* pointer = buffer)
            {
                var copied = PdfiumNative.FPDFAnnot_GetInkListPath(annot, path, pointer, points);
                if (copied == 0)
                {
                    continue;
                }

                strokes.Add(buffer
                    .Take((int)copied)
                    .Select(point => ((double)point.X, (double)point.Y))
                    .ToArray());
            }
        }

        return strokes.Count == 0 ? null : strokes;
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
