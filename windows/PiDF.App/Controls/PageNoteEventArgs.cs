namespace PiDF.App.Controls;

/// <summary>
/// El usuario ha pulsado encima de una nota y quiere leerla o cambiarla. La posición va en
/// DIP de la vista, para colocar la ventanita justo encima del sobre.
/// </summary>
public sealed class PageNoteEventArgs(
    int pageIndex,
    int annotationIndex,
    string text,
    double left,
    double top) : EventArgs
{
    /// <summary>Página de la nota (0-based).</summary>
    public int PageIndex { get; } = pageIndex;

    /// <summary>Índice de la anotación en la página.</summary>
    public int AnnotationIndex { get; } = annotationIndex;

    /// <summary>Lo que dice la nota.</summary>
    public string Text { get; } = text;

    /// <summary>Coordenada X del sobre, en DIP.</summary>
    public double Left { get; } = left;

    /// <summary>Coordenada Y del sobre, en DIP.</summary>
    public double Top { get; } = top;
}
