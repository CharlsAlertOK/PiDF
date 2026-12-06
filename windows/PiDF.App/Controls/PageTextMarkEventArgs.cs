using PiDF.Pdfium;

namespace PiDF.App.Controls;

/// <summary>
/// El usuario ha seleccionado texto con una herramienta de marca (resaltar, subrayar o
/// tachar). Lleva los recuadros de cada línea, en puntos de la página con el cero arriba.
/// </summary>
public sealed class PageTextMarkEventArgs(
    int pageIndex,
    IReadOnlyList<PdfTextBox> boxes) : EventArgs
{
    /// <summary>Página donde está el texto (0-based).</summary>
    public int PageIndex { get; } = pageIndex;

    /// <summary>Recuadros de las líneas seleccionadas.</summary>
    public IReadOnlyList<PdfTextBox> Boxes { get; } = boxes;
}
