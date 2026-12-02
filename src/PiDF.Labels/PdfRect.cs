using System.Globalization;

namespace PiDF.Labels;

/// <summary>Rectángulo en puntos PDF con el origen arriba a la izquierda (como se ve en pantalla).</summary>
public readonly record struct PdfRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public double Area => Width * Height;

    public double Aspect => Height <= 0 ? 0 : Width / Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static PdfRect FromBounds(double left, double top, double right, double bottom)
        => new(left, top, right - left, bottom - top);

    public PdfRect Inflate(double amount)
        => new(X - amount, Y - amount, Width + (amount * 2), Height + (amount * 2));

    /// <summary>Devuelve el mismo rectángulo ajustado al centro y sin salirse de la página.</summary>
    public PdfRect ClampTo(double pageWidth, double pageHeight)
    {
        var width = Math.Min(Width, pageWidth);
        var height = Math.Min(Height, pageHeight);
        var x = Math.Clamp(X, 0, Math.Max(0, pageWidth - width));
        var y = Math.Clamp(Y, 0, Math.Max(0, pageHeight - height));
        return new PdfRect(x, y, width, height);
    }

    /// <summary>Intersección de dos rectángulos; vacía si no se tocan.</summary>
    public PdfRect Intersect(PdfRect other)
    {
        var left = Math.Max(X, other.X);
        var top = Math.Max(Y, other.Y);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? default : FromBounds(left, top, right, bottom);
    }

    /// <summary>Relación entre el área de la intersección y el área de la unión.</summary>
    public double IntersectionOverUnion(PdfRect other)
    {
        var intersection = Intersect(other).Area;
        if (intersection <= 0)
        {
            return 0;
        }

        var union = Area + other.Area - intersection;
        return union <= 0 ? 0 : intersection / union;
    }

    /// <summary>
    /// Ajusta el rectángulo a la proporción indicada conservando el centro.
    /// Se expande (nunca se recorta el contenido).
    /// </summary>
    public PdfRect FitToAspect(double aspect)
    {
        if (aspect <= 0 || IsEmpty)
        {
            return this;
        }

        var current = Aspect;
        if (current > aspect)
        {
            var height = Width / aspect;
            return new PdfRect(X, Y - ((height - Height) / 2), Width, height);
        }

        var width = Height * aspect;
        return new PdfRect(X - ((width - Width) / 2), Y, width, Height);
    }

    /// <summary>
    /// Reduce el rectángulo a la proporción indicada sin salirse de la página,
    /// recortando el lado que sobra (para cuando el contenido llena el papel).
    /// </summary>
    public PdfRect ShrinkToAspect(double aspect, double pageWidth, double pageHeight)
    {
        if (aspect <= 0 || IsEmpty)
        {
            return this;
        }

        var current = Aspect;
        double width = Width;
        double height = Height;

        if (current > aspect)
        {
            width = Height * aspect;
        }
        else
        {
            height = Width / aspect;
        }

        var x = Math.Clamp(X + ((Width - width) / 2), 0, Math.Max(0, pageWidth - width));
        var y = Math.Clamp(Y + ((Height - height) / 2), 0, Math.Max(0, pageHeight - height));
        return new PdfRect(x, y, width, height);
    }

    public override string ToString()
        => string.Create(
            CultureInfo.InvariantCulture,
            $"({X:0.#}, {Y:0.#}) {Width:0.#}×{Height:0.#} pt");

    /// <summary>Convierte el rectángulo de coordenadas de pantalla a coordenadas PDF.</summary>
    public (double Left, double Bottom, double Right, double Top) ToPdfBox(double pageHeight)
        => (X, pageHeight - Bottom, Right, pageHeight - Y);
}
