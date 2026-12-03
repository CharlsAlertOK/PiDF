using System.Globalization;

namespace PiDF.Labels;

/// <summary>Tamaño de etiqueta expresado en puntos PDF (1 pt = 1/72 de pulgada).</summary>
public readonly record struct LabelSize(double WidthPoints, double HeightPoints)
{
    public const double PointsPerInch = 72;

    /// <summary>Etiqueta de 4×6 pulgadas en vertical (288 × 432 pt), el caso más habitual.</summary>
    public static LabelSize FourBySix { get; } = FromInches(4, 6);

    /// <summary>Etiqueta de 4×6 pulgadas en horizontal (432 × 288 pt).</summary>
    public static LabelSize FourBySixLandscape { get; } = FromInches(6, 4);

    public double Aspect => HeightPoints <= 0 ? 0 : WidthPoints / HeightPoints;

    public double AspectInverse => WidthPoints <= 0 ? 0 : HeightPoints / WidthPoints;

    public static LabelSize FromInches(double widthInches, double heightInches)
        => new(widthInches * PointsPerInch, heightInches * PointsPerInch);

    public LabelSize Rotated() => new(HeightPoints, WidthPoints);

    /// <summary>Tamaño orientado igual que el contenido detectado.</summary>
    public LabelSize MatchOrientationOf(double contentAspect)
        => contentAspect > 1 ? Rotated() : this;

    public override string ToString()
        => string.Create(
            CultureInfo.InvariantCulture,
            $"{WidthPoints / PointsPerInch:0.##}×{HeightPoints / PointsPerInch:0.##} in");
}
