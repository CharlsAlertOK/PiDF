using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PiDF.Pdfium.Interop;

/// <summary>
/// Enlaces directos a la API C pÃºblica de PDFium (BSD-3-Clause).
/// Solo se declaran las funciones que el proyecto usa realmente.
/// </summary>
internal static unsafe partial class PdfiumNative
{
    private const string Library = "pdfium";

    internal const int FPDF_ANNOT = 0x01;
    internal const int FPDF_LCD_TEXT = 0x02;
    internal const int FPDF_PRINTING = 0x800;

    internal const int FPDFBitmap_Gray = 1;
    internal const int FPDFBitmap_BGRA = 4;

    /// <summary><c>FPDF_NO_INCREMENTAL</c>: reescribe el documento completo.</summary>
    internal const uint FPDF_NO_INCREMENTAL = 1 << 1;

    internal const int FPDF_ERR_SUCCESS = 0;
    internal const int FPDF_ERR_PASSWORD = 4;

    /// <summary>Opciones de bÃºsqueda de texto de PDFium.</summary>
    internal const uint FPDF_MATCHCASE = 0x01;

    internal const uint FPDF_MATCHWHOLEWORD = 0x02;

    private static readonly delegate* unmanaged[Cdecl]<nint, void*, uint, int> WriteBlockPointer = &OnWriteBlock;

    // --- Biblioteca y documentos -------------------------------------------------

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_InitLibrary();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_DestroyLibrary();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint FPDF_GetLastError();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDF_LoadMemDocument64(nint dataBuffer, nuint size, nint password);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_CloseDocument(nint document);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDF_CreateNewDocument();

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_ImportPagesByIndex(
        nint destinationDocument,
        nint sourceDocument,
        int* pageIndices,
        uint length,
        int insertAt);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_SaveAsCopy(nint document, nint fileWrite, uint flags);

    // --- PÃ¡ginas -----------------------------------------------------------------

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDF_GetPageCount(nint document);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint FPDF_GetMetaText(
        nint document, [MarshalAs(UnmanagedType.LPStr)] string tag, nint buffer, uint length);
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDF_LoadPage(nint document, int pageIndex);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_ClosePage(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial double FPDF_GetPageWidth(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial double FPDF_GetPageHeight(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDF_GetPageSizeByIndex(
        nint document,
        int pageIndex,
        out double width,
        out double height);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPage_New(nint document, int pageIndex, double width, double height);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPage_SetMediaBox(nint page, float left, float bottom, float right, float top);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPage_SetCropBox(nint page, float left, float bottom, float right, float top);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GetMediaBox(
        nint page,
        out float left,
        out float bottom,
        out float right,
        out float top);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFPage_CountObjects(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPage_GetObject(nint page, int index);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPageObj_Transform(
        nint pageObject,
        double a,
        double b,
        double c,
        double d,
        double e,
        double f);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPage_TransformAnnots(
        nint page,
        double a,
        double b,
        double c,
        double d,
        double e,
        double f);

    // --- Objetos de contenido ---------------------------------------------------

    internal const int FPDF_PAGEOBJ_TEXT = 1;
    internal const int FPDF_PAGEOBJ_PATH = 2;
    internal const int FPDF_PAGEOBJ_IMAGE = 3;
    internal const int FPDF_PAGEOBJ_SHADING = 4;
    internal const int FPDF_PAGEOBJ_FORM = 5;

    internal const int FPDF_TEXTRENDERMODE_FILL = 0;
    internal const int FPDF_TEXTRENDERMODE_INVISIBLE = 3;

    internal const int FPDF_FLATTEN_FLAG_NONE = 0;


    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPageObj_NewTextObj(nint document, [MarshalAs(UnmanagedType.LPStr)] string font, float fontSize);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPageObj_CreateNewRect(float x, float y, float width, float height);

    /// <summary>Abre un trazado nuevo en el punto indicado (coordenadas PDF).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPageObj_CreateNewPath(float x, float y);

    /// <summary>Añade un segmento al trazado, hasta el punto indicado.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPath_LineTo(nint pathObject, float x, float y);

    /// <summary>Cierra el trazado (une el último punto con el primero).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPath_Close(nint pathObject);






    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFText_SetText(nint textObject, nint text);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPageObj_SetFillColor(nint pageObject, uint red, uint green, uint blue, uint alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFPageObj_GetFillColor(
        nint pageObject, uint* red, uint* green, uint* blue, uint* alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFPageObj_GetStrokeColor(
        nint pageObject, uint* red, uint* green, uint* blue, uint* alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPageObj_SetStrokeColor(nint pageObject, uint red, uint green, uint blue, uint alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPageObj_SetStrokeWidth(nint pageObject, float width);

    /// <summary>Modo de relleno del trazado: 0 ninguna, 1 alternativo, 2 por devanado.</summary>
    internal const int FPDF_FILLMODE_NONE = 0;
    internal const int FPDF_FILLMODE_ALTERNATE = 1;
    internal const int FPDF_FILLMODE_WINDING = 2;

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPath_SetDrawMode(nint pathObject, int fillMode, [MarshalAs(UnmanagedType.Bool)] bool stroke);

    /// <summary>Modo de mezcla del objeto: «Multiply» deja leer el texto que queda debajo.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPageObj_SetBlendMode(nint pageObject, [MarshalAs(UnmanagedType.LPStr)] string blendMode);



    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFTextObj_SetTextRenderMode(nint pageObject, int renderMode);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFPageObj_GetType(nint pageObject);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFPageObj_GetBounds(nint pageObject, float* left, float* bottom, float* right, float* top);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_InsertObject(nint page, nint pageObject);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_RemoveObject(nint page, nint pageObject);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPageObj_Destroy(nint pageObject);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_Flatten(nint page, int flags);

    // --- Anotaciones ----------------------------------------------------------

    internal const int AnnotColor = 0;

    /// <summary><c>FPDFANNOT_COLORTYPE_InteriorColor</c>: color de relleno de la anotación.</summary>
    internal const int AnnotInteriorColor = 1;

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFPage_GetAnnotCount(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPage_GetAnnot(nint page, int index);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFPage_CreateAnnot(nint page, int subtype);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPage_CloseAnnot(nint annot);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_RemoveAnnot(nint page, int index);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFAnnot_GetSubtype(nint annot);

    /// <summary>
    /// Lee un valor de texto del diccionario de la anotación (clave «T», «V», «FT»…).
    /// Devuelve una cadena vacía si la clave no está.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint FPDFAnnot_GetStringValue(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key, nint buffer, uint length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFAnnot_SetRect(nint annot, FsRectF* rect);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFAnnot_GetRect(nint annot, FsRectF* rect);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFAnnot_SetColor(nint annot, int colorType, uint red, uint green, uint blue, uint alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFAnnot_GetColor(
        nint annot, int colorType, uint* red, uint* green, uint* blue, uint* alpha);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFAnnot_GetInkListCount(nint annot);
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static unsafe partial uint FPDFAnnot_GetInkListPath(
        nint annot, int pathIndex, FsPointF* buffer, uint length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFAnnot_SetStringValue(nint annot, [MarshalAs(UnmanagedType.LPStr)] string key, nint value);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool FPDFAnnot_AddInkStroke(nint annot, FsPointF* points, nuint count);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFAnnot_RemoveInkList(nint annot);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFAnnot_SetBorder(nint annot, float horizontal, float vertical, float borderWidth);


    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFPage_GenerateContent(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFPage_GetRotation(nint page);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFPage_SetRotation(nint page, int rotate);

    // --- Mapa de bits y renderizado ----------------------------------------------

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFBitmap_CreateEx(int width, int height, int format, nint firstScan, int stride);




    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFBitmap_Destroy(nint bitmap);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFBitmap_FillRect(
        nint bitmap,
        int left,
        int top,
        int width,
        int height,
        uint color);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_RenderPageBitmap(
        nint bitmap,
        nint page,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int rotate,
        int flags);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDF_RenderPageBitmapWithMatrix(
        nint bitmap,
        nint page,
        in FsMatrix matrix,
        in FsRectF clipping,
        int flags);

    // --- Texto -------------------------------------------------------------------

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFText_LoadPage(nint page);

    /// <summary>
    /// Texto que contiene un objeto de texto. Con <paramref name="buffer"/> a 0 devuelve los
    /// bytes que hacen falta, incluido el BOM UTF-16.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint FPDFTextObj_GetText(nint textObject, nint textPage, nint buffer, uint length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFText_ClosePage(nint textPage);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_CountChars(nint textPage);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint FPDFText_GetUnicode(nint textPage, int index);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial double FPDFText_GetFontSize(nint textPage, int index);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_CountRects(nint textPage, int startIndex, int count);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFText_GetRect(
        nint textPage,
        int rectIndex,
        out double left,
        out double top,
        out double right,
        out double bottom);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_GetBoundedText(
        nint textPage,
        double left,
        double top,
        double right,
        double bottom,
        nint buffer,
        int length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_GetCharIndexAtPos(
        nint textPage,
        double x,
        double y,
        double xTolerance,
        double yTolerance);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial nint FPDFText_FindStart(nint textPage, nint findWhat, uint flags, int startIndex);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFText_FindNext(nint handle);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFText_FindPrev(nint handle);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_GetSchResultIndex(nint handle);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial int FPDFText_GetSchCount(nint handle);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial void FPDFText_FindClose(nint handle);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDFText_GetCharBox(
        nint textPage,
        int index,
        out double left,
        out double right,
        out double bottom,
        out double top);

    /// <summary>
    /// Convierte una coordenada de la pÃ¡gina (origen abajo a la izquierda) a
    /// coordenadas de dispositivo (origen arriba a la izquierda).
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_PageToDevice(
        nint page,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int rotate,
        double pageX,
        double pageY,
        out int deviceX,
        out int deviceY);

    /// <summary>
    /// La inversa de <see cref="FPDF_PageToDevice"/>: de coordenadas de dispositivo (origen
    /// arriba a la izquierda) a coordenadas de la página (origen abajo a la izquierda).
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool FPDF_DeviceToPage(
        nint page,
        int startX,
        int startY,
        int sizeX,
        int sizeY,
        int rotate,
        int deviceX,
        int deviceY,
        out double pageX,
        out double pageY);

    // --- Escritura ---------------------------------------------------------------
    /// <summary>
    /// Crea la estructura de escritura para <c>FPDF_SaveAsCopy</c>.
    /// El llamador debe liberar la estructura y el identificador con
    /// <see cref="FreeFileWrite"/>.
    /// </summary>
    internal static FpdfFileWrite* CreateFileWrite(Stream destination, out GCHandle handle)
    {
        handle = GCHandle.Alloc(destination);
        var writer = (FpdfFileWrite*)NativeMemory.Alloc((nuint)sizeof(FpdfFileWrite));
        writer->Version = 1;
        writer->WriteBlock = WriteBlockPointer;
        writer->State = GCHandle.ToIntPtr(handle);
        return writer;
    }

    internal static void FreeFileWrite(FpdfFileWrite* writer, GCHandle handle)
    {        if (writer is not null)
        {
            NativeMemory.Free(writer);
        }

        if (handle.IsAllocated)
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int OnWriteBlock(nint self, void* data, uint size)
    {
        try
        {
            var writer = (FpdfFileWrite*)self;
            var destination = (Stream)GCHandle.FromIntPtr(writer->State).Target!;
            destination.Write(new ReadOnlySpan<byte>(data, (int)size));
            return 1;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (ObjectDisposedException)
        {
            return 0;
        }
    }
}

/// <summary>
/// Estructura <c>FPDF_FILEWRITE</c>: permite a PDFium escribir el resultado en un
/// destino gestionado. <see cref="State"/> transporta el identificador del destino.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FpdfFileWrite
{
    public int Version;

    public delegate* unmanaged[Cdecl]<nint, void*, uint, int> WriteBlock;

    public nint State;
}

/// <summary>Matriz de transformación afín de PDFium (a, b, c, d, e, f).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FsMatrix
{
    public float A;
    public float B;
    public float C;
    public float D;
    public float E;
    public float F;
}

/// <summary>Rectángulo de PDFium.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FsRectF
{
    public float Left;
    public float Top;
    public float Right;
    public float Bottom;
}

/// <summary>Punto de PDFium.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FsPointF
{
    public float X;
    public float Y;
}