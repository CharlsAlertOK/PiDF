namespace PiDF.Printing;

/// <summary>Impresora disponible en el sistema.</summary>
public sealed record PrinterInfo
{
    public required string Name { get; init; }

    public required bool IsDefault { get; init; }

    public string? Driver { get; init; }

    public string? PortName { get; init; }

    public bool IsOffline { get; init; }

    public bool IsShared { get; init; }

    /// <summary>
    /// La impresora admite un tamaño parecido a 4×6 pulgadas, así que probablemente
    /// sea la de etiquetas.
    /// </summary>
    public bool SupportsLabels { get; init; }

    /// <summary>Nombre pensado para mostrar en la interfaz.</summary>
    public string DisplayName => IsDefault ? $"{Name} (predeterminada)" : Name;
}
