namespace PiDF.Pdfium;

/// <summary>
/// Operaciones sobre las páginas de un documento: reordenar, girar, eliminar,
/// mover y extraer. Se trabaja sobre una copia nueva, de modo que el original
/// nunca queda en un estado intermedio.
/// </summary>
public static class PdfPageOperations
{
    /// <summary>Reordena las páginas según <paramref name="order"/>.</summary>
    public static byte[] Reorder(byte[] source, IReadOnlyList<int> order, string? password = null)
        => Build(source, order, null, password);

    /// <summary>Extrae las páginas indicadas a un documento nuevo.</summary>
    public static byte[] Extract(byte[] source, IReadOnlyList<int> pages, string? password = null)
        => Build(source, pages, null, password);

    /// <summary>Elimina las páginas indicadas.</summary>
    public static byte[] Delete(byte[] source, IReadOnlyList<int> pagesToDelete, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pagesToDelete);

        using var document = PdfiumDocument.Load(source, password);

        var removed = new HashSet<int>(pagesToDelete);
        var remaining = Enumerable.Range(0, document.PageCount)
            .Where(index => !removed.Contains(index))
            .ToList();

        if (remaining.Count == 0)
        {
            throw new InvalidOperationException("No se pueden eliminar todas las páginas.");
        }

        return Build(source, remaining, null, password);
    }

    /// <summary>Mueve una página a otra posición.</summary>
    public static byte[] Move(byte[] source, int from, int to, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (from < 0 || from >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(from));
        }

        var order = Enumerable.Range(0, document.PageCount).ToList();
        var page = order[from];
        order.RemoveAt(from);
        order.Insert(Math.Clamp(to, 0, order.Count), page);

        return Build(source, order, null, password);
    }

    /// <summary>Gira una página en cuartos de vuelta (positivo = horario).</summary>
    public static byte[] Rotate(byte[] source, int pageIndex, int quarterTurns, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var order = Enumerable.Range(0, document.PageCount).ToList();
        return Build(source, order, new Dictionary<int, int> { [pageIndex] = quarterTurns }, password);
    }

    /// <summary>Gira todas las páginas.</summary>
    public static byte[] RotateAll(byte[] source, int quarterTurns, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        var rotations = new Dictionary<int, int>();
        for (var index = 0; index < document.PageCount; index++)
        {
            rotations[index] = quarterTurns;
        }

        var order = Enumerable.Range(0, document.PageCount).ToList();
        return Build(source, order, rotations, password);
    }

    private static byte[] Build(
        byte[] source,
        IReadOnlyList<int> order,
        Dictionary<int, int>? extraRotations,
        string? password)
    {
        if (order.Count == 0)
        {
            throw new InvalidOperationException("El documento resultante quedaría vacío.");
        }

        using var document = PdfiumDocument.Load(source, password);
        using var destination = PdfiumDocument.CreateNew();

        destination.ImportPages(document, order);

        for (var index = 0; index < order.Count; index++)
        {
            if (extraRotations is null || !extraRotations.TryGetValue(order[index], out var delta) || delta == 0)
            {
                continue;
            }

            using var page = destination.LoadPage(index);
            page.Rotation = ((page.Rotation + delta) % 4 + 4) % 4;
        }

        return destination.SaveBytes();
    }
}
