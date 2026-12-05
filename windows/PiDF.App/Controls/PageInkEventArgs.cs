namespace PiDF.App.Controls;

/// <summary>
/// Trazo a mano alzada dibujado sobre una página. Los puntos van en DIP de la vista,
/// con el origen arriba a la izquierda; la ventana los convierte a puntos del PDF.
/// </summary>
public sealed class PageInkEventArgs : EventArgs
{
    public PageInkEventArgs(int pageIndex, IReadOnlyList<(double X, double Y)> points)
    {
        PageIndex = pageIndex;
        Points = points;
    }

    public int PageIndex { get; }

    public IReadOnlyList<(double X, double Y)> Points { get; }
}
