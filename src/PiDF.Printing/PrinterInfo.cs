namespace PiDF.Printing;

/// <summary>Probabilidad de que una impresora sea la de etiquetas.</summary>
public enum LabelLikelihood
{
    /// <summary>Impresora virtual (PDF, XPS, fax): nunca es la de etiquetas.</summary>
    None = 0,

    /// <summary>Admite medios grandes: es una impresora de documentos normal.</summary>
    Low = 1,

    /// <summary>No publica tamaños de papel, algo habitual en controladores térmicos.</summary>
    Medium = 2,

    /// <summary>Solo admite medios pequeños o su nombre lo indica.</summary>
    High = 3,
}

/// <summary>Impresora disponible en el sistema.</summary>
public sealed record PrinterInfo
{
    public required string Name { get; init; }

    public required bool IsDefault { get; init; }

    public string? Driver { get; init; }

    public string? PortName { get; init; }

    public bool IsOffline { get; init; }

    public bool IsShared { get; init; }

    public LabelLikelihood Likelihood { get; init; } = LabelLikelihood.Low;

    /// <summary>La impresora parece la de etiquetas.</summary>
    public bool SupportsLabels => Likelihood >= LabelLikelihood.Medium;

    /// <summary>Impresora virtual (PDF, XPS, fax): nunca es la de etiquetas.</summary>
    public bool IsVirtual => Likelihood == LabelLikelihood.None;

    /// <summary>Nombre pensado para mostrar en la interfaz.</summary>
    public string DisplayName
    {
        get
        {
            var tags = new List<string>(2);

            if (IsDefault)
            {
                tags.Add("predeterminada");
            }

            if (Likelihood == LabelLikelihood.High)
            {
                tags.Add("etiquetas");
            }
            else if (Likelihood == LabelLikelihood.Medium)
            {
                tags.Add("¿etiquetas?");
            }

            return tags.Count == 0 ? Name : $"{Name} ({string.Join(", ", tags)})";
        }
    }
}
