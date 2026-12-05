using PiDF.Pdf;
using PiDF.Pdfium;

namespace PiDF.Tests;

/// <summary>
/// Cubre el camino que usa la compresión: páginas JPEG con el tamaño de página original.
/// </summary>
public sealed class ImageToPdfTests
{
    // JPEG blanco de 16×16 generado con GDI+. Sirve porque lo único que importa
    // es que sea un JPEG válido con sus dimensiones reales.
    private const string JpegBlanco =
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD9U6KKKAP/2Q==";

    private static byte[] Jpeg => Convert.FromBase64String(JpegBlanco);

    [Fact]
    public void FromJpegsWithSize_ConservaElTamanoDePaginaYPoneUnaPaginaPorImagen()
    {
        var pdf = ImageToPdf.FromJpegsWithSize(
        [
            new ImageToPdf.JpegPage(Jpeg, 595.28, 841.89),
            new ImageToPdf.JpegPage(Jpeg, 288, 432),
        ]);

        using var documento = PdfiumDocument.Load(pdf);

        Assert.Equal(2, documento.PageCount);

        using var primera = documento.LoadPage(0);
        Assert.Equal(595.28, primera.Width, 1);
        Assert.Equal(841.89, primera.Height, 1);

        using var segunda = documento.LoadPage(1);
        Assert.Equal(288, segunda.Width, 1);
        Assert.Equal(432, segunda.Height, 1);
    }

    [Fact]
    public void FromJpegsWithSize_RechazaLaListaVacia()
    {
        Assert.Throws<ArgumentException>(() => ImageToPdf.FromJpegsWithSize([]));
    }

    [Fact]
    public void FromJpegsFitToPage_UsaElTamanoCartaYCentraSinDeformar()
    {
        // Las dos imágenes son cuadradas de 16×16: en una carta (612×792) deben
        // quedar de 612×612, es decir, centradas con 90 pt arriba y abajo.
        var pdf = ImageToPdf.FromJpegsFitToPage([Jpeg, Jpeg], 612, 792);

        using var documento = PdfiumDocument.Load(pdf);

        Assert.Equal(2, documento.PageCount);

        using var pagina = documento.LoadPage(0);
        Assert.Equal(612, pagina.Width, 1);
        Assert.Equal(792, pagina.Height, 1);

        // El flujo de contenido va sin comprimir: ahí se comprueba el encaje exacto.
        var texto = System.Text.Encoding.ASCII.GetString(pdf);
        Assert.Contains("612 0 0 612 0 90 cm", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void FromJpegsFitToPage_RechazaLaListaVacia()
    {
        Assert.Throws<ArgumentException>(() => ImageToPdf.FromJpegsFitToPage([], 612, 792));
    }
}
