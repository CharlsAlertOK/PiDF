using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PiDF.PdfWrite;

/// <summary>
/// Inserta imágenes (logos, sellos, firmas escaneadas) dentro de un PDF existente.
/// </summary>
/// <remarks>
/// PDFium no puede: crea el objeto imagen en memoria, pero al guardar no lo escribe porque no
/// añade objetos indirectos al documento. PDFsharp sí reconstruye el archivo y conserva el
/// contenido original, así que es el que se usa para esta tarea.
/// </remarks>
public static class PdfImageStamper
{
    /// <summary>
    /// Dibuja una imagen en una página. Las coordenadas son puntos PDF, con el origen abajo
    /// a la izquierda, igual que el resto de la aplicación.
    /// </summary>
    /// <param name="pdf">Documento de partida.</param>
    /// <param name="pageIndex">Página donde se dibuja (0-based).</param>
    /// <param name="image">Bytes de la imagen: PNG, JPEG, BMP o GIF.</param>
    /// <param name="left">Distancia al borde izquierdo, en puntos.</param>
    /// <param name="bottom">Distancia al borde inferior, en puntos.</param>
    /// <param name="width">Ancho con el que se dibuja.</param>
    /// <param name="height">Alto con el que se dibuja.</param>
    /// <param name="password">Contraseña del PDF de partida, si la tiene.</param>
    /// <returns>El PDF con la imagen dentro.</returns>
    public static byte[] AddImage(
        byte[] pdf,
        int pageIndex,
        byte[] image,
        double left,
        double bottom,
        double width,
        double height,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);

        if (image.Length == 0)
        {
            throw new ArgumentException("La imagen está vacía.", nameof(image));
        }

        using var entrada = new MemoryStream(pdf, writable: false);
        using var document = Open(entrada, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var page = document.Pages[pageIndex];
        var pageHeight = page.Height.Point;

        using var imageStream = new MemoryStream(image, writable: false);
        using var xImage = XImage.FromStream(imageStream);
        using var graphics = XGraphics.FromPdfPage(page);

        // XGraphics mide desde arriba; se convierte desde el origen de PDF.
        var top = pageHeight - bottom - height;
        graphics.DrawImage(xImage, left, top, width, height);

        return Save(document);
    }

    /// <summary>Medidas de una imagen sin dibujarla, para conservar su proporción.</summary>
    public static (double Width, double Height) MeasureImage(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);

        using var stream = new MemoryStream(image, writable: false);
        using var xImage = XImage.FromStream(stream);
        return (xImage.PixelWidth, xImage.PixelHeight);
    }

    internal static PdfDocument Open(Stream stream, string? password)
    {
        try
        {
            return string.IsNullOrEmpty(password)
                ? PdfReader.Open(stream, PdfDocumentOpenMode.Modify)
                : PdfReader.Open(stream, password, PdfDocumentOpenMode.Modify);
        }
        catch (PdfReaderException exception)
        {
            throw new InvalidOperationException(
                $"PDFsharp no pudo abrir el documento: {exception.Message}", exception);
        }
    }

    internal static byte[] Save(PdfDocument document)
    {
        using var salida = new MemoryStream();
        document.Save(salida, closeStream: false);
        return salida.ToArray();
    }
}
