namespace PiDF.Pdfium;

/// <summary>
/// Los datos mínimos para escribir una anotación en una página. Va aparte de
/// <c>PiDF.Annotations</c> para que el motor no dependa del modelo.
/// </summary>
/// <param name="Subtype">Nombre del tipo en PDF: <c>Highlight</c>, <c>Square</c>, <c>Ink</c>…</param>
public readonly record struct PdfAnnotSpec(
    string Subtype,
    double Left,
    double Bottom,
    double Right,
    double Top,
    byte Red,
    byte Green,
    byte Blue,
    byte Alpha = 255,
    string? Contents = null,
    IReadOnlyList<(double X, double Y)>? Ink = null,
    string? Author = null,
    bool Filled = false,
    double BorderWidth = 0)
{
    /// <summary>Convierte el nombre del tipo al número que espera PDFium (-1 si no se conoce).</summary>
    public static int SubtypeToPdfium(string subtype) => subtype switch
    {
        "Text" => 1,
        "FreeText" => 3,
        "Line" => 4,
        "Square" => 5,
        "Circle" => 6,
        "Highlight" => 9,
        "Underline" => 10,
        "StrikeOut" => 12,
        "Stamp" => 13,
        "Ink" => 15,
        _ => -1,
    };
}
