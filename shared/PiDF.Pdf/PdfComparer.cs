using PiDF.Pdfium;

namespace PiDF.Pdf;

/// <summary>
/// Lo que cambia en una página entre dos versiones del documento: las líneas que solo
/// están en la primera y las que solo están en la segunda.
/// </summary>
public sealed record PageDifference(int PageIndex, IReadOnlyList<string> Removed, IReadOnlyList<string> Added)
{
    /// <summary>Número de página empezando en 1, para enseñarlo.</summary>
    public int PageNumber => PageIndex + 1;

    public bool IsDifferent => Removed.Count > 0 || Added.Count > 0;
}

/// <summary>
/// Compara dos versiones de un documento por el texto de cada página. No mira el aspecto:
/// dos PDF escaneados sin capa de texto saldrán siempre iguales.
/// </summary>
public static class PdfComparer
{
    /// <summary>Diferencias página a página. Las páginas iguales no aparecen en la lista.</summary>
    public static IReadOnlyList<PageDifference> Compare(byte[] first, byte[] second, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        using var documentA = PdfiumDocument.Load(first, password);
        using var documentB = PdfiumDocument.Load(second, password);

        var total = Math.Max(documentA.PageCount, documentB.PageCount);
        var differences = new List<PageDifference>();

        for (var index = 0; index < total; index++)
        {
            var linesA = index < documentA.PageCount
                ? SplitLines(documentA.GetTextLayout(index).Text)
                : [];

            var linesB = index < documentB.PageCount
                ? SplitLines(documentB.GetTextLayout(index).Text)
                : [];

            if (linesA.SequenceEqual(linesB, StringComparer.Ordinal))
            {
                continue;
            }

            var removed = linesA.Except(linesB, StringComparer.Ordinal).ToList();
            var added = linesB.Except(linesA, StringComparer.Ordinal).ToList();

            differences.Add(new PageDifference(index, removed, added));
        }

        return differences;
    }

    private static List<string> SplitLines(string text) => text
        .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(line => line.Trim())
        .Where(line => line.Length > 0)
        .ToList();
}
