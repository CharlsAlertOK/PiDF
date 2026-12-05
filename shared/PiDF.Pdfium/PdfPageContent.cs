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
