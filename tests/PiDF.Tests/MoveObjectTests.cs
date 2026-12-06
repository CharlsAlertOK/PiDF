using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// La herramienta de mano mueve lo que hay bajo el cursor. Si esto falla, el usuario
/// arrastra y no pasa nada, que es justo lo que hay que evitar.
/// </summary>
[Collection("PDFium")]
public sealed class MoveObjectTests
{
    [Fact]
    public void AnImageCanBeFoundAndMoved()
    {
        // ImageToPdf incrusta el JPEG tal cual: una página de 16×16 pt con la imagen.
        var conImagen = ImageToPdf.FromJpeg(RedJpeg);

        var encontrado = PdfStamping.FindHit(conImagen, 0, 8, 8);
        Assert.Equal(PdfStamping.HitKind.Content, encontrado.Kind);

        var movido = PdfStamping.MoveHit(conImagen, 0, 8, 8, 40, 30);

        using var documento = PdfiumDocument.Load(movido);
        using var pagina = documento.LoadPage(0);

        var bounds = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(bounds);
        Assert.InRange(bounds.Value.Left, 39, 41);
        Assert.InRange(bounds.Value.Bottom, -31, -29);
    }

    /// <summary>JPEG rojo diminuto, igual que el que usan las pruebas de imágenes.</summary>
    private static byte[] RedJpeg => Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD9U6KKKAP/2Q==");

    [Fact]
    public void AnAnnotationIsFoundAndMoved()
    {
        byte[] conAnotacion;
        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage()))
        {
            using var pagina = documento.LoadPage(0);

            // Cuadrado en coordenadas del PDF: de (100, 400) a (250, 500).
            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec("Square", 100, 400, 250, 500, 255, 0, 0)));
            conAnotacion = documento.SaveBytes();
        }

        // Su centro, en coordenadas de pantalla (Y desde arriba): 792 - 450 = 342.
        var encontrado = PdfStamping.FindHit(conAnotacion, 0, 175, 342);
        Assert.Equal(PdfStamping.HitKind.Annotation, encontrado.Kind);

        var movido = PdfStamping.MoveHit(conAnotacion, 0, 175, 342, 50, 30);

        using var documento2 = PdfiumDocument.Load(movido);
        using var pagina2 = documento2.LoadPage(0);

        var anotacion = Assert.Single(pagina2.ReadAnnotations());
        Assert.Equal(150, anotacion.Left, 1);
        Assert.Equal(370, anotacion.Bottom, 1);
    }

    [Fact]
    public void RemovingAHitErasesWhateverIsThere()
    {
        byte[] conAnotacion;
        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage()))
        {
            using var pagina = documento.LoadPage(0);
            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec("Text", 100, 400, 130, 430, 255, 200, 0, Contents: "Hola")));
            conAnotacion = documento.SaveBytes();
        }

        var limpio = PdfStamping.RemoveHit(conAnotacion, 0, 115, 377);

        using var documento2 = PdfiumDocument.Load(limpio);
        using var pagina2 = documento2.LoadPage(0);
        Assert.Equal(0, pagina2.AnnotationCount);
    }
}
