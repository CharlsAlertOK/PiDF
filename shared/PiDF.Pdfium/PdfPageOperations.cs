using PiDF.Pdfium.Interop;

namespace PiDF.Pdfium;

/// <summary>
/// Operaciones sobre las páginas de un documento: reordenar, girar, eliminar,
/// mover y extraer. Se trabaja sobre una copia nueva, de modo que el original
/// nunca queda en un estado intermedio.
/// </summary>
public static class PdfPageOperations
{
    /// <summary>Hoja carta en puntos PDF (8,5 × 11 pulgadas).</summary>
    public const double LetterWidth = 612;

    /// <summary>Alto de una hoja carta en puntos PDF.</summary>
    public const double LetterHeight = 792;

    /// <summary>Crea un documento nuevo con una sola página en blanco.</summary>
    public static byte[] CreateBlankDocument(
        double width = LetterWidth,
        double height = LetterHeight)
    {
        using var document = PdfiumDocument.CreateNew();
        using var page = document.AppendBlankPage(width, height);

        return document.SaveBytes();
    }

    /// <summary>Añade una página en blanco al final del documento.</summary>
    public static byte[] AppendBlankPage(
        byte[] source,
        double width = LetterWidth,
        double height = LetterHeight,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);
        using var page = document.AppendBlankPage(width, height);

        return document.SaveBytes();
    }

    /// <summary>Reordena las páginas según <paramref name="order"/>.</summary>
    public static byte[] Reorder(byte[] source, IReadOnlyList<int> order, string? password = null)
        => Build(source, order, null, password);

    /// <summary>Campos de formulario de todo el documento, en orden de página.</summary>
    public static IReadOnlyList<PdfFormField> GetFormFields(byte[] source, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);
        var fields = new List<PdfFormField>();

        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);
            fields.AddRange(page.GetFormFields());
        }

        return fields;
    }

    /// <summary>
    /// Rellena los campos indicados (nombre → valor) y devuelve el documento resultante.
    /// Solo toca las anotaciones de formulario que ya existen: no crea campos nuevos.
    /// </summary>
    /// <returns>Cuántos widgets se actualizaron.</returns>
    public static byte[] FillForm(
        byte[] source,
        IReadOnlyDictionary<string, string> values,
        out int updated,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (values.Count == 0)
        {
            throw new ArgumentException("No hay ningún valor que escribir.", nameof(values));
        }

        using var document = PdfiumDocument.Load(source, password);

        updated = 0;
        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);

            foreach (var (name, value) in values)
            {
                updated += page.SetFormFieldValue(name, value);
            }
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Inserta todas las páginas de <paramref name="source"/> dentro de
    /// <paramref name="target"/> a partir de <paramref name="atIndex"/> (0-based). Si el
    /// índice es el número de páginas del destino, se añaden al final.
    /// </summary>
    public static byte[] Insert(
        byte[] target,
        byte[] source,
        int atIndex,
        string? password = null,
        string? sourcePassword = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);

        using var destination = PdfiumDocument.Load(target, password);
        using var origin = PdfiumDocument.Load(source, sourcePassword);

        if (origin.PageCount == 0)
        {
            throw new InvalidOperationException("El documento que se quiere insertar no tiene páginas.");
        }

        var insertAt = Math.Clamp(atIndex, 0, destination.PageCount);
        var all = Enumerable.Range(0, origin.PageCount).ToList();

        // Se construye un documento nuevo importando por tandas en orden. Importar dentro
        // del documento ya cargado y con índice no aplica los cambios en este PDFium
        // (comprobado: el documento se quedaba con las páginas de antes).
        using var result = PdfiumDocument.CreateNew();

        if (insertAt > 0)
        {
            result.ImportPages(destination, Enumerable.Range(0, insertAt).ToList());
        }

        result.ImportPages(origin, all);

        if (insertAt < destination.PageCount)
        {
            result.ImportPages(
                destination,
                Enumerable.Range(insertAt, destination.PageCount - insertAt).ToList());
        }

        return result.SaveBytes();
    }

    /// <summary>Extrae las páginas indicadas a un documento nuevo.</summary>
    public static byte[] Extract(byte[] source, IReadOnlyList<int> pages, string? password = null)        => Build(source, pages, null, password);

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

    /// <summary>
    /// Recorta la página al área indicada (coordenadas PDF, cero abajo a la izquierda): la
    /// página queda de ese tamaño y el contenido se desplaza para que el trozo elegido ocupe
    /// toda la hoja nueva.
    /// </summary>
    public static byte[] CropPage(
        byte[] source,
        int pageIndex,
        double left,
        double bottom,
        double right,
        double top,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var ancho = right - left;
        var alto = top - bottom;

        if (ancho < 4 || alto < 4)
        {
            throw new InvalidOperationException("La zona para recortar es demasiado pequeña.");
        }

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        using var page = document.LoadPage(pageIndex);

        // Se mueve el contenido (objetos y anotaciones) para que la esquina elegida quede en (0,0).
        var izquierda = Math.Min(left, right);
        var abajo = Math.Min(bottom, top);

        _ = PdfPageContent.MoveAllObjects(page, -izquierda, -abajo);

        page.TransformAnnotations(1, 0, 0, 1, -izquierda, -abajo);

        PdfiumNative.FPDFPage_SetMediaBox(page.Handle, 0, 0, (float)ancho, (float)alto);
        PdfiumNative.FPDFPage_SetCropBox(page.Handle, 0, 0, (float)ancho, (float)alto);

        return document.SaveBytes();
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
