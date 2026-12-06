namespace PiDF.App.Controls;

/// <summary>
/// Cambio de tamaño pedido arrastrando una esquina del objeto seleccionado. El factor es
/// el tamaño nuevo entre el que tenía: 2 lo dobla, 0.5 lo deja a la mitad.
/// </summary>
public sealed class PageObjectResizeEventArgs(
    int pageIndex,
    int objectIndex,
    double x,
    double y,
    double factorX,
    double factorY) : EventArgs
{
    /// <summary>Página donde está el objeto (0-based).</summary>
    public int PageIndex { get; } = pageIndex;

    /// <summary>Índice del objeto, o -1 si no se sabe.</summary>
    public int ObjectIndex { get; } = objectIndex;

    /// <summary>Punto donde se agarró, en puntos de la página.</summary>
    public double X { get; } = x;

    /// <summary>Punto donde se agarró, en puntos de la página.</summary>
    public double Y { get; } = y;

    /// <summary>Cuánto crece a lo ancho.</summary>
    public double FactorX { get; } = factorX;

    /// <summary>Cuánto crece a lo alto.</summary>
    public double FactorY { get; } = factorY;
}
