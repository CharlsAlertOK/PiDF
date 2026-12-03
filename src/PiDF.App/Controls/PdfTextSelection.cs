namespace PiDF.App.Controls;

/// <summary>Texto seleccionado con el ratón dentro de una página.</summary>
/// <param name="PageIndex">Página donde está la selección.</param>
/// <param name="Start">Índice del primer carácter.</param>
/// <param name="Length">Número de caracteres seleccionados.</param>
public sealed record PdfTextSelection(int PageIndex, int Start, int Length)
{
    public int End => Start + Length;

    public bool IsEmpty => Length <= 0;
}

/// <summary>Argumentos del cambio de selección de texto.</summary>
public sealed class PageTextSelectionEventArgs(int pageIndex, int start, int length) : EventArgs
{
    public int PageIndex { get; } = pageIndex;

    public int Start { get; } = start;

    public int Length { get; } = length;

    public PdfTextSelection ToSelection() => new(PageIndex, Start, Length);
}

/// <summary>Coincidencia de búsqueda que la vista debe resaltar.</summary>
/// <param name="PageIndex">Página donde está la coincidencia.</param>
/// <param name="Start">Índice del primer carácter.</param>
/// <param name="Length">Longitud de la coincidencia.</param>
/// <param name="IsCurrent">Si es la coincidencia activa (la que se está recorriendo).</param>
public sealed record PdfSearchHighlight(int PageIndex, int Start, int Length, bool IsCurrent);
