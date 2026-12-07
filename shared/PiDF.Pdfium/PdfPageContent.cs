using PiDF.Pdfium.Interop;

namespace PiDF.Pdfium;

/// <summary>
/// Escribe contenido nuevo dentro de una página existente: imágenes, texto y aplanado de
/// anotaciones. Es la base de las marcas de agua, la numeración, los sellos y las firmas.
/// </summary>
/// <remarks>
/// PDFium solo aplica los cambios de contenido después de <c>FPDFPage_GenerateContent</c>, y
/// ese paso va aquí dentro: quien llama no tiene que acordarse. Los objetos nuevos se crean
/// con el documento de la página, se transforman y se insertan antes de generar.
/// </remarks>
public static unsafe class PdfPageContent
{
    /// <summary>Objeto de texto.</summary>
    public const int TypeText = PdfiumNative.FPDF_PAGEOBJ_TEXT;

    /// <summary>Objeto de imagen.</summary>
    public const int TypeImage = PdfiumNative.FPDF_PAGEOBJ_IMAGE;

    /// <summary>Objeto de trazado (líneas, rectángulos, curvas).</summary>
    public const int TypePath = PdfiumNative.FPDF_PAGEOBJ_PATH;

    /// <summary>
    /// Escribe texto en la página con una fuente estándar. El punto indicado es el centro del
    /// texto, no la esquina: así se coloca una marca de agua sin medir a mano.
    /// </summary>
    public static bool AddText(
        PdfiumPage page,
        string text,
        double centerX,
        double centerY,
        double fontSize,
        byte red,
        byte green,
        byte blue,
        byte alpha = 255,
        double rotationDegrees = 0,
        string font = "Helvetica",
        bool invisible = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fontSize, 0);

        var textObject = PdfiumNative.FPDFPageObj_NewTextObj(page.DocumentHandle, font, (float)fontSize);
        if (textObject == 0)
        {
            return false;
        }

        if (!SetWideString(textObject, text))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(textObject, red, green, blue, alpha);
        if (invisible)
        {
            PdfiumNative.FPDFTextObj_SetTextRenderMode(textObject, PdfiumNative.FPDF_TEXTRENDERMODE_INVISIBLE);
        }

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, textObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        // La caja del texto solo es fiable una vez está dentro de la página: se mide aquí y se
        // mueve al punto pedido girando sobre su propio centro.
        if (!PdfiumNative.FPDFPage_GenerateContent(page.Handle))
        {
            return false;
        }

        float left, bottom, right, top;
        if (!PdfiumNative.FPDFPageObj_GetBounds(textObject, &left, &bottom, &right, &top))
        {
            left = 0;
            bottom = 0;
            right = (float)(text.Length * fontSize * 0.5);
            top = (float)fontSize;
        }

        var radians = rotationDegrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);

        var currentCenterX = (left + right) / 2.0;
        var currentCenterY = (bottom + top) / 2.0;

        var moveX = centerX - ((cos * currentCenterX) - (sin * currentCenterY));
        var moveY = centerY - ((sin * currentCenterX) + (cos * currentCenterY));

        PdfiumNative.FPDFPageObj_Transform(textObject, cos, sin, -sin, cos, moveX, moveY);

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Escribe texto ajustado a un recuadro: se escala para ocupar el ancho indicado. Es lo que
    /// necesita la capa de texto del OCR, donde cada palabra tiene su caja.
    /// </summary>
    public static bool AddTextInBox(
        PdfiumPage page,
        string text,
        double left,
        double bottom,
        double right,
        double top,
        bool invisible = true,
        byte red = 0,
        byte green = 0,
        byte blue = 0,
        string font = "Helvetica")
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var boxWidth = right - left;
        var boxHeight = top - bottom;
        if (boxWidth < 1 || boxHeight < 1)
        {
            return false;
        }

        var textObject = PdfiumNative.FPDFPageObj_NewTextObj(page.DocumentHandle, font, (float)boxHeight);
        if (textObject == 0)
        {
            return false;
        }

        if (!SetWideString(textObject, text))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(textObject, red, green, blue, 255);
        if (invisible)
        {
            PdfiumNative.FPDFTextObj_SetTextRenderMode(textObject, PdfiumNative.FPDF_TEXTRENDERMODE_INVISIBLE);
        }

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, textObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        if (!PdfiumNative.FPDFPage_GenerateContent(page.Handle))
        {
            return false;
        }

        float measuredLeft, measuredBottom, measuredRight, measuredTop;
        if (!PdfiumNative.FPDFPageObj_GetBounds(textObject, &measuredLeft, &measuredBottom, &measuredRight, &measuredTop))
        {
            return true;
        }

        var measuredWidth = measuredRight - measuredLeft;
        if (measuredWidth <= 0)
        {
            return true;
        }

        // Escala uniforme por el ancho para no deformar la letra, y centrado vertical.
        var scale = boxWidth / measuredWidth;
        var scaledHeight = (measuredTop - measuredBottom) * scale;

        var offsetX = left - (measuredLeft * scale);
        var offsetY = bottom + ((boxHeight - scaledHeight) / 2) - (measuredBottom * scale);

        PdfiumNative.FPDFPageObj_Transform(
            textObject, scale, 0, 0, scale, (float)offsetX, (float)offsetY);

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Escribe una línea de texto alineada a la izquierda. La Y es la base de la letra, en
    /// coordenadas PDF. Es lo que necesita un documento hecho con texto reconocido.
    /// </summary>
    public static bool AddLeftAlignedText(
        PdfiumPage page,
        string text,
        double left,
        double baselineY,
        double fontSize,
        byte red = 0,
        byte green = 0,
        byte blue = 0,
        string font = "Helvetica")
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fontSize, 0);

        var textObject = PdfiumNative.FPDFPageObj_NewTextObj(page.DocumentHandle, font, (float)fontSize);
        if (textObject == 0)
        {
            return false;
        }

        if (!SetWideString(textObject, text))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(textObject, red, green, blue, 255);

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, textObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(textObject);
            return false;
        }

        if (!PdfiumNative.FPDFPage_GenerateContent(page.Handle))
        {
            return false;
        }

        unsafe
        {
            float measuredLeft, measuredBottom, measuredRight, measuredTop;
            if (PdfiumNative.FPDFPageObj_GetBounds(textObject, &measuredLeft, &measuredBottom, &measuredRight, &measuredTop))
            {
                var offsetX = left - measuredLeft;
                var offsetY = baselineY - measuredBottom;

                PdfiumNative.FPDFPageObj_Transform(textObject, 1, 0, 0, 1, offsetX, offsetY);
                _ = PdfiumNative.FPDFPage_GenerateContent(page.Handle);
            }
        }

        return true;
    }

    /// <summary>Número de objetos de contenido de la página.</summary>
    public static int CountObjects(PdfiumPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PdfiumNative.FPDFPage_CountObjects(page.Handle);
    }

    /// <summary>Tipo de un objeto de la página, o <c>0</c> si el índice no existe.</summary>
    public static int GetObjectType(PdfiumPage page, int index)
    {
        ArgumentNullException.ThrowIfNull(page);
        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        return pageObject == 0 ? 0 : PdfiumNative.FPDFPageObj_GetType(pageObject);
    }

    /// <summary>Recuadro que ocupa un objeto de contenido, en coordenadas de la página.</summary>
    public static (double Left, double Bottom, double Right, double Top)? GetObjectBounds(PdfiumPage page, int index)
    {
        ArgumentNullException.ThrowIfNull(page);
        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        if (pageObject == 0)
        {
            return null;
        }

        float left, bottom, right, top;
        return PdfiumNative.FPDFPageObj_GetBounds(pageObject, &left, &bottom, &right, &top)
            ? (left, bottom, right, top)
            : null;
    }

    /// <summary>
    /// Borra los objetos de contenido que caen total o parcialmente dentro de una zona. Es la
    /// base de la redacción: el texto y las imágenes marcados desaparecen del documento.
    /// </summary>
    /// <returns>Cuántos objetos se eliminaron.</returns>
    public static int RemoveObjectsInArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top)
    {
        ArgumentNullException.ThrowIfNull(page);

        var removed = 0;

        // Se recorre hacia atrás porque al borrar cambian los índices.
        for (var index = CountObjects(page) - 1; index >= 0; index--)
        {
            if (GetObjectBounds(page, index) is not { } box)
            {
                continue;
            }

            if (box.Right < left || box.Left > right || box.Top < bottom || box.Bottom > top)
            {
                continue;
            }

            var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
            if (pageObject != 0 && PdfiumNative.FPDFPage_RemoveObject(page.Handle, pageObject))
            {
                PdfiumNative.FPDFPageObj_Destroy(pageObject);
                removed++;
            }
        }

        if (removed > 0)
        {
            _ = PdfiumNative.FPDFPage_GenerateContent(page.Handle);
        }

        return removed;
    }

    /// <summary>Texto que contiene un objeto de texto de la página, o <c>null</c> si no lo es.</summary>
    public static string? GetTextOfObject(PdfiumPage page, int index)
    {
        ArgumentNullException.ThrowIfNull(page);

        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        if (pageObject == 0 || PdfiumNative.FPDFPageObj_GetType(pageObject) != TypeText)
        {
            return null;
        }

        var textPage = PdfiumNative.FPDFText_LoadPage(page.Handle);
        if (textPage == 0)
        {
            return null;
        }

        try
        {
            var necesarios = PdfiumNative.FPDFTextObj_GetText(pageObject, textPage, 0, 0);
            if (necesarios <= 2)
            {
                return string.Empty;
            }

            var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal((int)necesarios);
            try
            {
                if (PdfiumNative.FPDFTextObj_GetText(pageObject, textPage, buffer, necesarios) == 0)
                {
                    return null;
                }

                // Llega en UTF-16 y, según la versión, con o sin BOM al principio.
                var texto = System.Runtime.InteropServices.Marshal.PtrToStringUni(buffer) ?? string.Empty;
                return texto.Length > 0 && texto[0] == '\uFEFF' ? texto[1..] : texto;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            PdfiumNative.FPDFText_ClosePage(textPage);
        }
    }

    /// <summary>
    /// Cambia el texto de un objeto de texto conservando su fuente, su tamaño y su posición:
    /// es la forma de editar de verdad, sin tapar el original ni borrar la línea entera.
    /// </summary>
    public static bool SetTextOfObject(PdfiumPage page, int index, string text)
    {
        ArgumentNullException.ThrowIfNull(page);

        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        if (pageObject == 0 || PdfiumNative.FPDFPageObj_GetType(pageObject) != TypeText)
        {
            return false;
        }

        var puntero = System.Runtime.InteropServices.Marshal.StringToHGlobalUni(text);
        try
        {
            if (!PdfiumNative.FPDFText_SetText(pageObject, puntero))
            {
                return false;
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FreeHGlobal(puntero);
        }

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Sustituye un trozo de texto dentro del objeto de texto indicado y deja el resto igual.
    /// Devuelve <c>false</c> si el objeto no es de texto o no contiene ese trozo.
    /// </summary>
    public static bool ReplaceTextInObject(PdfiumPage page, int index, string buscado, string reemplazo)
    {
        if (buscado.Length == 0)
        {
            return false;
        }

        var actual = GetTextOfObject(page, index);
        if (actual is null || !actual.Contains(buscado, StringComparison.Ordinal))
        {
            return false;
        }

        return SetTextOfObject(page, index, actual.Replace(buscado, reemplazo, StringComparison.Ordinal));
    }

    /// <summary>
    /// Busca las marcas de este color que se solapan con la zona. Se usa para recortar la capa
    /// anterior en vez de borrarla entera: si se resalta una palabra dentro de una frase ya
    /// resaltada, la frase tiene que seguir resaltada.
    /// </summary>
    public static unsafe IReadOnlyList<(int Index, double Left, double Bottom, double Right, double Top)> FindMarksInArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        byte red,
        byte green,
        byte blue,
        double minimo = 0.05)
    {
        ArgumentNullException.ThrowIfNull(page);

        var encontradas = new List<(int, double, double, double, double)>();
        var zonaIzquierda = Math.Min(left, right);
        var zonaDerecha = Math.Max(left, right);
        var zonaAbajo = Math.Min(bottom, top);
        var zonaArriba = Math.Max(bottom, top);

        for (var index = 0; index < CountObjects(page); index++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
            if (pageObject == 0 || PdfiumNative.FPDFPageObj_GetType(pageObject) != TypePath)
            {
                continue;
            }

            if (!TieneEseColor(pageObject, red, green, blue))
            {
                continue;
            }

            if (GetObjectBounds(page, index) is not { } box)
            {
                continue;
            }

            if (!SeSolapan(
                    box.Left,
                    box.Bottom,
                    box.Right,
                    box.Top,
                    zonaIzquierda,
                    zonaAbajo,
                    zonaDerecha,
                    zonaArriba,
                    minimo))
            {
                continue;
            }

            encontradas.Add((index, box.Left, box.Bottom, box.Right, box.Top));
        }

        return encontradas;
    }

    /// <summary>
    /// Borra las marcas de este mismo color que se solapan con la zona (tanto rellenos como
    /// líneas). Sirve para que marcar dos veces lo mismo no apile capas que tapen el texto.
    /// </summary>
    /// <returns>Cuántas capas se quitaron.</returns>
    public static int RemoveMarksInArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        byte red,
        byte green,
        byte blue,
        double minimo = 0.6)
    {
        var quitados = 0;

        foreach (var marca in FindMarksInArea(page, left, bottom, right, top, red, green, blue, minimo))
        {
            if (RemoveObject(page, marca.Index))
            {
                quitados++;
            }
        }

        return quitados;
    }


    /// <summary>
    /// Si dos cajas se pisan lo bastante: el área común tiene que ser al menos
    /// <paramref name="minimo"/> de la caja más pequeña de las dos.
    /// </summary>
    private static bool SeSolapan(
        double aLeft,
        double aBottom,
        double aRight,
        double aTop,
        double bLeft,
        double bBottom,
        double bRight,
        double bTop,
        double minimo)
    {
        var izquierda = Math.Max(aLeft, bLeft);
        var derecha = Math.Min(aRight, bRight);
        var abajo = Math.Max(aBottom, bBottom);
        var arriba = Math.Min(aTop, bTop);

        if (derecha <= izquierda || arriba <= abajo)
        {
            return false;
        }

        var areaA = (aRight - aLeft) * (aTop - aBottom);
        var areaB = (bRight - bLeft) * (bTop - bBottom);

        // Una raya no tiene alto: se compara por su largo y por lo cerca que está de la otra.
        if (areaA < 0.5 || areaB < 0.5)
        {
            var solapeX = derecha - izquierda;
            var anchoMenor = Math.Min(aRight - aLeft, bRight - bLeft);
            var distanciaY = Math.Abs(((aTop + aBottom) / 2) - ((bTop + bBottom) / 2));

            return anchoMenor > 0 && solapeX >= anchoMenor * minimo && distanciaY <= 2;
        }

        var comun = (derecha - izquierda) * (arriba - abajo);
        var menor = Math.Min(areaA, areaB);

        return menor > 0 && comun >= menor * minimo;
    }

    private static unsafe bool TieneEseColor(nint pageObject, byte red, byte green, byte blue)
    {
        uint r = 0, g = 0, b = 0, a = 0;

        if (PdfiumNative.FPDFPageObj_GetFillColor(pageObject, &r, &g, &b, &a)
            && a > 0
            && Coincide(r, g, b, red, green, blue))
        {
            return true;
        }

        return PdfiumNative.FPDFPageObj_GetStrokeColor(pageObject, &r, &g, &b, &a)
            && a > 0
            && Coincide(r, g, b, red, green, blue);
    }

    private static bool Coincide(uint r, uint g, uint b, byte red, byte green, byte blue)
        => Math.Abs((int)r - red) <= 3 && Math.Abs((int)g - green) <= 3 && Math.Abs((int)b - blue) <= 3;

    /// <summary>Quita un objeto de contenido concreto de la página.</summary>
    public static bool RemoveObject(PdfiumPage page, int index)
    {
        ArgumentNullException.ThrowIfNull(page);

        if (!RemoveObjectQuietly(page, index))
        {
            return false;
        }

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Quita un objeto sin rehacer el contenido de la página. Se usa en lotes: se quitan y se
    /// insertan todos y al final se llama a <see cref="SaveContent"/> una sola vez, que es lo
    /// que de verdad cuesta en una página grande.
    /// </summary>
    public static bool RemoveObjectQuietly(PdfiumPage page, int index)
    {
        ArgumentNullException.ThrowIfNull(page);

        if (index < 0 || index >= CountObjects(page))
        {
            return false;
        }

        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);

        // No se destruye a mano: en las versiones nuevas de PDFium los objetos son del
        // documento y liberarlos aquí dejaba la página corrupta (y el programa se caía al
        // guardar o al cerrar). El documento los libera al soltarse.
        return pageObject != 0 && PdfiumNative.FPDFPage_RemoveObject(page.Handle, pageObject);
    }

    /// <summary>Rehace el flujo de contenido de la página después de varios cambios seguidos.</summary>
    public static bool SaveContent(PdfiumPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Pinta un rectángulo relleno. Sirve para tapar un texto o una imagen antes de escribir
    /// encima: es la forma de «corregir» un PDF sin reescribir su contenido original.
    /// </summary>
    public static bool FillRectangle(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        byte red = 255,
        byte green = 255,
        byte blue = 255,
        byte alpha = 255)
    {
        ArgumentNullException.ThrowIfNull(page);

        var width = right - left;
        var height = top - bottom;
        if (width < 0.5 || height < 0.5)
        {
            return false;
        }

        var pathObject = PdfiumNative.FPDFPageObj_CreateNewRect(
            (float)left, (float)bottom, (float)width, (float)height);

        if (pathObject == 0)
        {
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(pathObject, red, green, blue, alpha);

        // Sin fijar el modo de dibujo el rectángulo se inserta pero no se pinta.
        _ = PdfiumNative.FPDFPath_SetDrawMode(pathObject, PdfiumNative.FPDF_FILLMODE_ALTERNATE, false);

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, pathObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(pathObject);
            return false;
        }

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Pinta un rectángulo translúcido con mezcla multiplicar: el texto de debajo se sigue
    /// leyendo. Es lo que se usa para resaltar, y se ve en cualquier lector porque queda
    /// dentro del contenido de la página (PDFium no genera la apariencia de la anotación).
    /// </summary>
    public static bool HighlightArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        byte red = 255,
        byte green = 212,
        byte blue = 0,
        byte alpha = 110,
        bool generateContent = true)
    {
        ArgumentNullException.ThrowIfNull(page);

        var width = right - left;
        var height = top - bottom;
        if (width < 0.5 || height < 0.5)
        {
            return false;
        }

        var pathObject = PdfiumNative.FPDFPageObj_CreateNewRect(
            (float)left, (float)bottom, (float)width, (float)height);

        if (pathObject == 0)
        {
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(pathObject, red, green, blue, alpha);

        // El modo de mezcla «Multiply» no se aplica sin un grupo de transparencia y deja el
        // objeto sin pintar; con alfa baja se lee igual el texto que queda debajo.
        _ = PdfiumNative.FPDFPath_SetDrawMode(pathObject, PdfiumNative.FPDF_FILLMODE_ALTERNATE, false);
        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, pathObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(pathObject);
            return false;
        }

        return !generateContent || PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>Dibuja el borde de un rectángulo con el color y el grosor indicados.</summary>
    public static bool StrokeRectangle(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        byte red,
        byte green,
        byte blue,
        double strokeWidth = 1.5,
        bool generateContent = true)
    {
        ArgumentNullException.ThrowIfNull(page);

        var width = right - left;
        var height = top - bottom;
        if (width < 0.5 || height < 0.5)
        {
            return false;
        }

        var pathObject = PdfiumNative.FPDFPageObj_CreateNewRect(
            (float)left, (float)bottom, (float)width, (float)height);

        if (pathObject == 0)
        {
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(pathObject, 0, 0, 0, 0);
        PdfiumNative.FPDFPageObj_SetStrokeColor(pathObject, red, green, blue, 255);
        PdfiumNative.FPDFPageObj_SetStrokeWidth(pathObject, (float)Math.Clamp(strokeWidth, 0.1, 40));
        _ = PdfiumNative.FPDFPath_SetDrawMode(pathObject, PdfiumNative.FPDF_FILLMODE_NONE, true);

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, pathObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(pathObject);
            return false;
        }

        return !generateContent || PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>Dibuja una línea (subrayado, tachado o flecha) con el color y el grosor indicados.</summary>
    public static bool StrokeLine(
        PdfiumPage page,
        double startX,
        double startY,
        double endX,
        double endY,
        byte red,
        byte green,
        byte blue,
        double strokeWidth = 1.5,
        bool generateContent = true)
    {
        ArgumentNullException.ThrowIfNull(page);

        // Un trazado de verdad, de un punto al otro. Antes se creaba un rectángulo con el
        // ancho y el alto del segmento: en diagonal eso no era una línea sino un cuadrado.
        var pathObject = PdfiumNative.FPDFPageObj_CreateNewPath((float)startX, (float)startY);

        if (pathObject == 0)
        {
            return false;
        }

        if (!PdfiumNative.FPDFPath_LineTo(pathObject, (float)endX, (float)endY))
        {
            PdfiumNative.FPDFPageObj_Destroy(pathObject);
            return false;
        }

        PdfiumNative.FPDFPageObj_SetFillColor(pathObject, 0, 0, 0, 0);
        PdfiumNative.FPDFPageObj_SetStrokeColor(pathObject, red, green, blue, 255);
        PdfiumNative.FPDFPageObj_SetStrokeWidth(pathObject, (float)Math.Clamp(strokeWidth, 0.1, 40));
        _ = PdfiumNative.FPDFPath_SetDrawMode(pathObject, PdfiumNative.FPDF_FILLMODE_NONE, true);

        if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, pathObject))
        {
            PdfiumNative.FPDFPageObj_Destroy(pathObject);
            return false;
        }

        return !generateContent || PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Mueve y escala los objetos de contenido que caen dentro de una zona. Con
    /// <paramref name="scale"/> a 1 solo se desplazan; con un valor distinto se encogen o se
    /// agrandan alrededor de la esquina inferior izquierda.
    /// </summary>
    /// <returns>Cuántos objetos se tocaron.</returns>
    public static int TransformObjectsInArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top,
        double offsetX,
        double offsetY,
        double scale = 1)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(scale, 0);

        var moved = 0;

        for (var index = CountObjects(page) - 1; index >= 0; index--)
        {
            if (GetObjectBounds(page, index) is not { } box)
            {
                continue;
            }

            // Solo los que están dentro de la zona marcada.
            if (box.Left < left || box.Right > right || box.Bottom < bottom || box.Top > top)
            {
                continue;
            }

            var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
            if (pageObject == 0)
            {
                continue;
            }

            // La escala se aplica desde la esquina inferior izquierda del objeto.
            var anchorX = box.Left;
            var anchorY = box.Bottom;

            PdfiumNative.FPDFPageObj_Transform(
                pageObject,
                scale,
                0,
                0,
                scale,
                (float)((anchorX * (1 - scale)) + offsetX),
                (float)((anchorY * (1 - scale)) + offsetY));

            moved++;
        }

        if (moved > 0)
        {
            _ = PdfiumNative.FPDFPage_GenerateContent(page.Handle);
        }

        return moved;
    }

    /// <summary>
    /// Índice del primer objeto de imagen cuya caja contiene el punto, de arriba abajo (el
    /// último pintado es el que se ve). <c>-1</c> si no hay ninguna imagen ahí.
    /// </summary>
    public static int FindImageAt(PdfiumPage page, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(page);

        for (var index = CountObjects(page) - 1; index >= 0; index--)
        {
            if (GetObjectType(page, index) != TypeImage)
            {
                continue;
            }

            if (GetObjectBounds(page, index) is not { } box)
            {
                continue;
            }

            if (x >= box.Left && x <= box.Right && y >= box.Bottom && y <= box.Top)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Mueve un objeto concreto (por índice) el desplazamiento indicado.</summary>
    public static bool MoveObject(PdfiumPage page, int index, double offsetX, double offsetY)
    {
        ArgumentNullException.ThrowIfNull(page);

        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        if (pageObject == 0)
        {
            return false;
        }

        PdfiumNative.FPDFPageObj_Transform(pageObject, 1, 0, 0, 1, (float)offsetX, (float)offsetY);
        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Desplaza todos los objetos de la página con una sola regeneración del contenido.
    /// </summary>
    /// <remarks>
    /// Regenerar el contenido es lo caro: hacerlo una vez por objeto, como se hacía al
    /// recortar, tardaba segundos en páginas con muchos objetos.
    /// </remarks>
    /// <returns>Cuántos objetos se movieron.</returns>
    public static int MoveAllObjects(PdfiumPage page, double offsetX, double offsetY, bool generateContent = true)
    {
        ArgumentNullException.ThrowIfNull(page);

        var movidos = 0;
        var total = CountObjects(page);

        for (var index = 0; index < total; index++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
            if (pageObject == 0)
            {
                continue;
            }

            PdfiumNative.FPDFPageObj_Transform(pageObject, 1, 0, 0, 1, (float)offsetX, (float)offsetY);
            movidos++;
        }

        if (movidos > 0 && generateContent)
        {
            _ = PdfiumNative.FPDFPage_GenerateContent(page.Handle);
        }

        return movidos;
    }

    /// <summary>
    /// Cambia el tamaño de un objeto estirándolo desde su centro. Los factores se calculan
    /// como el tamaño nuevo entre el actual.
    /// </summary>
    public static bool ScaleObject(PdfiumPage page, int index, double factorX, double factorY)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(factorX, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(factorY, 0);

        var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, index);
        if (pageObject == 0 || GetObjectBounds(page, index) is not { } box)
        {
            return false;
        }

        var centroX = (box.Left + box.Right) / 2;
        var centroY = (box.Bottom + box.Top) / 2;

        PdfiumNative.FPDFPageObj_Transform(
            pageObject,
            factorX,
            0,
            0,
            factorY,
            centroX - (centroX * factorX),
            centroY - (centroY * factorY));

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>
    /// Pone un objeto delante o detrás del resto. El contenido se dibuja en el orden de la
    /// lista, así que basta con reinsertarlo al principio o al final.
    /// </summary>
    public static bool ReorderObject(PdfiumPage page, int index, bool alFrente)
    {
        ArgumentNullException.ThrowIfNull(page);

        var total = CountObjects(page);
        if (index < 0 || index >= total || total < 2)
        {
            return index >= 0 && index < total;
        }

        // PDFium no sabe insertar en una posición: se sacan todos y se vuelven a meter
        // en el orden deseado. Sacar un objeto no lo destruye.
        var objetos = new List<nint>(total);
        for (var i = 0; i < total; i++)
        {
            var pageObject = PdfiumNative.FPDFPage_GetObject(page.Handle, i);
            if (pageObject != 0)
            {
                objetos.Add(pageObject);
            }
        }

        if (objetos.Count != total)
        {
            return false;
        }

        var elegido = objetos[index];
        objetos.RemoveAt(index);

        if (alFrente)
        {
            objetos.Add(elegido);
        }
        else
        {
            objetos.Insert(0, elegido);
        }

        foreach (var pageObject in objetos)
        {
            if (!PdfiumNative.FPDFPage_RemoveObject(page.Handle, pageObject))
            {
                return false;
            }
        }

        foreach (var pageObject in objetos)
        {
            if (!PdfiumNative.FPDFPage_InsertObject(page.Handle, pageObject))
            {
                return false;
            }
        }

        return PdfiumNative.FPDFPage_GenerateContent(page.Handle);
    }

    /// <summary>Índices de los objetos de contenido que caen dentro de una zona.</summary>
    public static IReadOnlyList<int> FindObjectsInArea(
        PdfiumPage page,
        double left,
        double bottom,
        double right,
        double top)
    {
        ArgumentNullException.ThrowIfNull(page);

        var encontrados = new List<int>();

        for (var index = 0; index < CountObjects(page); index++)
        {
            if (GetObjectBounds(page, index) is not { } box)
            {
                continue;
            }

            if (box.Right < left || box.Left > right || box.Top < bottom || box.Bottom > top)
            {
                continue;
            }

            encontrados.Add(index);
        }

        return encontrados;
    }

    /// <summary>
    /// Convierte las anotaciones (formularios, resaltados, sellos…) en contenido fijo de la
    /// página, de forma que ya no se puedan editar ni mover.
    /// </summary>
    public static bool FlattenAnnotations(PdfiumPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return PdfiumNative.FPDFPage_Flatten(page.Handle, PdfiumNative.FPDF_FLATTEN_FLAG_NONE);
    }

    private static bool SetWideString(nint textObject, string text)
    {
        fixed (char* chars = text)
        {
            return PdfiumNative.FPDFText_SetText(textObject, (nint)chars);
        }
    }
}
