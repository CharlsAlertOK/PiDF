using System.Windows;

namespace PiDF.App.Controls;

/// <summary>
/// El usuario ha arrastrado dentro de la zona marcada. El desplazamiento va en puntos
/// PDF, positivo hacia la derecha y hacia abajo (como se ve en pantalla).
/// </summary>
public sealed class PageAreaMoveEventArgs : EventArgs
{
    public PageAreaMoveEventArgs(int pageIndex, double offsetX, double offsetY)
    {
        PageIndex = pageIndex;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    public int PageIndex { get; }

    public double OffsetX { get; }

    public double OffsetY { get; }

    public Size Offset => new(OffsetX, OffsetY);
}
