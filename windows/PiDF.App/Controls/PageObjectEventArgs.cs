using System.Windows;

namespace PiDF.App.Controls;

/// <summary>
/// Arrastre de un objeto de contenido con la herramienta de mano. El desplazamiento va en
/// puntos PDF, con el eje Y hacia abajo, igual que el ratón.
/// </summary>
public sealed class PageObjectEventArgs(int pageIndex, int objectIndex, double offsetX, double offsetY, double startX = 0, double startY = 0)
    : EventArgs
{
    public int PageIndex { get; } = pageIndex;

    /// <summary>Índice del objeto dentro de la página.</summary>
    public int ObjectIndex { get; } = objectIndex;

    public double OffsetX { get; } = offsetX;

    public double OffsetY { get; } = offsetY;

    /// <summary>Dónde se empezó a arrastrar, en puntos desde la esquina superior izquierda.</summary>
    public double StartX { get; } = startX;

    public double StartY { get; } = startY;
}

/// <summary>
/// Botón derecho sobre una página: la zona pulsada en puntos del PDF (origen arriba a la
/// izquierda) y el punto en DIP, que es donde hay que abrir el menú.
/// </summary>
public sealed class PageContextEventArgs(int pageIndex, double x, double y, Point position) : EventArgs
{
    public int PageIndex { get; } = pageIndex;

    public double X { get; } = x;

    public double Y { get; } = y;

    /// <summary>Punto en DIP dentro del control, para colocar el menú.</summary>
    public Point Position { get; } = position;
}
