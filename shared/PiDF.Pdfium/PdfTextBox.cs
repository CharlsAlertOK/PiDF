namespace PiDF.Pdfium;

/// <summary>
/// Recuadro en el espacio de pantalla: origen arriba a la izquierda y unidades en
/// puntos PDF, tal y como se ve la página (con su rotación aplicada).
/// </summary>
public readonly record struct PdfTextBox(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public double CenterX => (Left + Right) / 2;

    public double CenterY => (Top + Bottom) / 2;

    /// <summary>Distancia horizontal al recuadro (0 si la coordenada cae dentro).</summary>
    public double DistanceX(double x) => x < Left ? Left - x : x > Right ? x - Right : 0;

    /// <summary>Distancia vertical al recuadro (0 si la coordenada cae dentro).</summary>
    public double DistanceY(double y) => y < Top ? Top - y : y > Bottom ? y - Bottom : 0;

    public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Top && y <= Bottom;

    public PdfTextBox Union(PdfTextBox other)
        => new(
            Math.Min(Left, other.Left),
            Math.Min(Top, other.Top),
            Math.Max(Right, other.Right),
            Math.Max(Bottom, other.Bottom));

    public override string ToString()
        => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({Left:0.#}, {Top:0.#}) {Width:0.#}×{Height:0.#}");
}
