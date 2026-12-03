using System.Windows;

namespace PiDF.App.Controls;

/// <summary>Rectángulo seleccionado por el usuario, expresado en puntos PDF.</summary>
public sealed class PageSelectionEventArgs(int pageIndex, double x, double y, double width, double height) : EventArgs
{
    public int PageIndex { get; } = pageIndex;

    public double X { get; } = x;

    public double Y { get; } = y;

    public double Width { get; } = width;

    public double Height { get; } = height;

    public Rect ToRect() => new(X, Y, Width, Height);
}
