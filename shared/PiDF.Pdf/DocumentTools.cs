using PiDF.Pdfium;

namespace PiDF.Pdf;

/// <summary>
/// Operaciones sobre documentos completos: unir varios PDFs en uno y sacar partes.
/// Trabajan con los bytes en memoria, así que sirven igual para la interfaz, la nube o
/// la línea de comandos.
/// </summary>
public static class DocumentTools
{
    /// <summary>Une varios PDFs en uno, en el orden dado.</summary>
    public static byte[] Merge(IEnumerable<byte[]> documents, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(documents);

        using var destino = PdfiumDocument.CreateNew();
        var unidos = 0;

        foreach (var contenido in documents)
        {
            ArgumentNullException.ThrowIfNull(contenido);

            using var origen = PdfiumDocument.Load(contenido, password);
            if (origen.PageCount == 0)
            {
                continue;
            }

            var indices = new List<int>(origen.PageCount);
            for (var i = 0; i < origen.PageCount; i++)
            {
                indices.Add(i);
            }

            unidos += destino.ImportPages(origen, indices);
        }

        if (unidos == 0)
        {
            throw new InvalidOperationException("No hay ninguna página que unir.");
        }

        return destino.SaveBytes();
    }

    /// <summary>
    /// Saca un PDF nuevo con el rango indicado (índices desde 0, ambos incluidos).
    /// Devuelve los bytes del nuevo documento.
    /// </summary>
    public static byte[] ExtractRange(byte[] document, int desde, int hasta, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var origen = PdfiumDocument.Load(document, password);
        var total = origen.PageCount;

        if (total == 0)
        {
            throw new InvalidOperationException("El documento no tiene páginas.");
        }

        var primero = Math.Clamp(Math.Min(desde, hasta), 0, total - 1);
        var ultimo = Math.Clamp(Math.Max(desde, hasta), 0, total - 1);

        var indices = new List<int>(ultimo - primero + 1);
        for (var i = primero; i <= ultimo; i++)
        {
            indices.Add(i);
        }

        using var destino = PdfiumDocument.CreateNew();
        destino.ImportPages(origen, indices);

        return destino.SaveBytes();
    }

    /// <summary>
    /// Divide el documento en trozos de <paramref name="paginasPorParte"/> páginas.
    /// El último puede tener menos.
    /// </summary>
    public static IReadOnlyList<byte[]> Split(byte[] document, int paginasPorParte, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (paginasPorParte < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(paginasPorParte), "Cada parte tiene que tener al menos una página.");
        }

        using var origen = PdfiumDocument.Load(document, password);
        var total = origen.PageCount;
        var partes = new List<byte[]>();

        if (total == 0)
        {
            return partes;
        }

        for (var inicio = 0; inicio < total; inicio += paginasPorParte)
        {
            var indices = new List<int>();
            for (var i = inicio; i < Math.Min(inicio + paginasPorParte, total); i++)
            {
                indices.Add(i);
            }

            using var parte = PdfiumDocument.CreateNew();
            parte.ImportPages(origen, indices);
            partes.Add(parte.SaveBytes());
        }

        return partes;
    }

    /// <summary>Cuántas páginas tiene un PDF.</summary>
    public static int CountPages(byte[] document, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var documento = PdfiumDocument.Load(document, password);
        return documento.PageCount;
    }
}
