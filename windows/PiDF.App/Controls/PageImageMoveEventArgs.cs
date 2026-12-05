using System.Windows;

namespace PiDF.App.Controls;

/// <summary>
/// Arrastre de una imagen que ya está en la página. El origen y el desplazamiento van en puntos
/// PDF, con el eje Y hacia abajo, que es como se mueve el ratón por la pantalla.
/// </summary>
public sealed class PageImageMoveEventArgs(
    int pageIndex,
    double startX,
    double startY,
    double offsetX,
    double offsetY) : EventArgs
{
    public int PageIndex { get; } = pageIndex;

    /// <summary>Dónde se empezó a arrastrar, desde la esquina superior izquierda.</summary>
    public double StartX { get; } = startX;

    public double StartY { get; } = startY;

    /// <summary>Cuánto se ha movido, en puntos (positivo a la derecha y hacia abajo).</summary>
    public double OffsetX { get; } = offsetX;

    public double OffsetY { get; } = offsetY;

    public Point Offset => new(OffsetX, OffsetY);
}
