using PiDF.Labels;

namespace PiDF.App.Labels;

/// <summary>Tamaño de etiqueta disponible en el selector.</summary>
public sealed record LabelSizeOption(string Name, LabelSize Size)
{
    public override string ToString() => Name;

    public static IReadOnlyList<LabelSizeOption> Defaults { get; } =
    [
        new("4 × 6 in (10 × 15 cm)", LabelSize.FourBySix),
        new("100 × 150 mm", LabelSize.FromInches(100 / 25.4, 150 / 25.4)),
        new("A6 (105 × 148 mm)", LabelSize.FromInches(105 / 25.4, 148 / 25.4)),
    ];
}
