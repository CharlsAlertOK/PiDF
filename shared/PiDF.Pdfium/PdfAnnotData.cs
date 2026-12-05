namespace PiDF.Pdfium;

/// <summary>
/// Una anotación leída del PDF: tipo, caja, color, texto, autor y los trazos de tinta.
/// Es lo que hace falta para exportarla a XFDF o para copiarla a otro documento.
/// </summary>
/// <param name="Subtype">Nombre del tipo en PDF: <c>Highlight</c>, <c>Ink</c>, <c>Square</c>…</param>
public readonly record struct PdfAnnotData(
    string Subtype,
    double Left,
    double Bottom,
    double Right,
    double Top,
    byte Red,
    byte Green,
    byte Blue,
    byte Alpha,
    string? Contents,
    string? Author,
    IReadOnlyList<IReadOnlyList<(double X, double Y)>>? Ink = null)
{
    /// <summary>Convierte el número de PDFium al nombre del tipo.</summary>
    public static string NameFromPdfium(int subtype) => subtype switch
    {
        1 => "Text",
        2 => "Link",
        3 => "FreeText",
        4 => "Line",
        5 => "Square",
        6 => "Circle",
        9 => "Highlight",
        10 => "Underline",
        12 => "StrikeOut",
        13 => "Stamp",
        15 => "Ink",
        _ => "Square",
    };
}
