namespace PiDF.Pdfium;

/// <summary>Coincidencia de una búsqueda de texto dentro de una página.</summary>
public readonly record struct PdfTextMatch(int Start, int Length)
{
    public int End => Start + Length;
}

/// <summary>Una coincidencia de búsqueda junto con la página donde está.</summary>
public readonly record struct PdfSearchHit(int PageIndex, PdfTextMatch Match)
{
    public int Start => Match.Start;

    public int Length => Match.Length;

    public override string ToString() => $"Página {PageIndex + 1} · {Start}..{Match.End}";
}
