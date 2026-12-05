using PiDF.Pdfium;
using PiDF.PdfWrite;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Lo que hace falta para «editar» un PDF sin reescribirlo: tapar una zona con un relleno y
/// mover o escalar lo que ya está dibujado. Se comprueba con PDFium, que es el que lo lee.
/// </summary>
[Collection("PDFium")]
public sealed class EditContentTests
{
    // JPEG rojo de 16×16.
    private static readonly byte[] RedJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD50ooor8MP9Uz/2Q==");

    [Fact]
    public void CoveringAnAreaPaintsOverWhatWasThere()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        byte[] guardado;
        using (var documento = PdfiumDocument.Load(original))
        {
            using var pagina = documento.LoadPage(0);

            Assert.True(PdfPageContent.FillRectangle(pagina, 60, 600, 550, 760));

            guardado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(guardado);
        using var paginaReleida = releido.LoadPage(0);

        // La página se pinta y la zona tapada queda blanca: el texto sigue debajo, pero no se ve.
        const int ancho = 612;
        const int alto = 792;
        var pixeles = new byte[ancho * alto * 4];
        paginaReleida.RenderPage(pixeles, ancho, alto, ancho * 4);

        var blancos = 0;
        for (var i = 0; i < pixeles.Length; i += 4)
        {
            if (pixeles[i] > 240 && pixeles[i + 1] > 240 && pixeles[i + 2] > 240)
            {
                blancos++;
            }
        }

        // Casi toda la franja superior está en blanco tras el relleno.
        Assert.True(blancos > ancho * 100, $"Solo {blancos} píxeles blancos.");
    }

    [Fact]
    public void ARectangleWithNoAreaIsIgnored()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        using var pagina = documento.LoadPage(0);

        Assert.False(PdfPageContent.FillRectangle(pagina, 100, 100, 100.1, 100.1));
    }

    [Fact]
    public void AnImageCanBeFoundAndMoved()
    {
        var conImagen = PdfImageStamper.AddImage(MinimalPdfFactory.BlankPage(), 0, RedJpeg, 100, 100, 120, 120);

        using var documento = PdfiumDocument.Load(conImagen);
        using var pagina = documento.LoadPage(0);

        var indice = PdfPageContent.FindImageAt(pagina, 160, 160);
        Assert.True(indice >= 0, "No se encontró la imagen bajo el punto.");

        var antes = PdfPageContent.GetObjectBounds(pagina, indice);
        Assert.NotNull(antes);

        Assert.True(PdfPageContent.MoveObject(pagina, indice, 40, 20));

        var despues = PdfPageContent.GetObjectBounds(pagina, indice);
        Assert.NotNull(despues);

        Assert.InRange(despues.Value.Left - antes.Value.Left, 39, 41);
        Assert.InRange(despues.Value.Bottom - antes.Value.Bottom, 19, 21);
    }

    [Fact]
    public void ClickingOutsideAnImageFindsNothing()
    {
        var conImagen = PdfImageStamper.AddImage(MinimalPdfFactory.BlankPage(), 0, RedJpeg, 100, 100, 120, 120);

        using var documento = PdfiumDocument.Load(conImagen);
        using var pagina = documento.LoadPage(0);

        Assert.Equal(-1, PdfPageContent.FindImageAt(pagina, 400, 400));
    }

    [Fact]
    public void ScalingAnAreaShrinksWhatIsInside()
    {
        var conImagen = PdfImageStamper.AddImage(MinimalPdfFactory.BlankPage(), 0, RedJpeg, 100, 100, 120, 120);

        using var documento = PdfiumDocument.Load(conImagen);
        using var pagina = documento.LoadPage(0);

        var indice = PdfPageContent.FindImageAt(pagina, 160, 160);
        var antes = PdfPageContent.GetObjectBounds(pagina, indice);
        Assert.NotNull(antes);

        var movidos = PdfPageContent.TransformObjectsInArea(pagina, 90, 90, 230, 230, 0, 0, 0.5);
        Assert.Equal(1, movidos);

        var despues = PdfPageContent.GetObjectBounds(pagina, indice);
        Assert.NotNull(despues);

        var anchoAntes = antes.Value.Right - antes.Value.Left;
        var anchoDespues = despues.Value.Right - despues.Value.Left;

        Assert.InRange(anchoDespues / anchoAntes, 0.48, 0.52);
    }

    [Fact]
    public void TextCanBeWrittenOverACoveredArea()
    {
        var original = MinimalPdfFactory.TextDocument("Importe: 100");

        // Tapar y escribir encima: así se «corrige» un documento sin tocar su texto original.
        var tapado = PdfStamping.Cover(original, new EditArea(0, 60, 40, 552, 140));
        var resultado = PdfStamping.WriteText(tapado, new EditArea(0, 60, 40, 552, 140), ["Importe: 250"], 24);

        using var releido = PdfiumDocument.Load(resultado);
        Assert.Contains("Importe: 250", releido.GetTextLayout(0).Text, StringComparison.Ordinal);

        // El texto original sigue debajo: tapar no borra, para eso está la redacción.
        Assert.Contains("Importe: 100", releido.GetTextLayout(0).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void WritingTextOutOfTheDocumentIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfStamping.Cover(
            MinimalPdfFactory.BlankPage(),
            new EditArea(7, 10, 10, 100, 100)));

        Assert.Throws<ArgumentOutOfRangeException>(() => PdfStamping.WriteText(
            MinimalPdfFactory.BlankPage(),
            new EditArea(-1, 10, 10, 100, 100),
            ["hola"],
            12));
    }

    [Fact]
    public void MovingAnImageFromAPointReturnsItsIndex()
    {
        var original = PdfImageStamper.AddImage(MinimalPdfFactory.BlankPage(), 0, RedJpeg, 100, 200, 120, 120);

        var alto = 792.0;
        var indice = PdfStamping.MoveImage(original, 0, 160, alto - 260, 30, 25, out var movido);

        Assert.True(indice >= 0, "No se encontró ninguna imagen en ese punto.");
        Assert.NotSame(original, movido);

        using var documento = PdfiumDocument.Load(movido);
        using var pagina = documento.LoadPage(0);

        var bounds = PdfPageContent.GetObjectBounds(pagina, indice);
        Assert.NotNull(bounds);
        Assert.InRange(bounds.Value.Left, 129, 131);
    }

    [Fact]
    public void MovingWhereThereIsNoImageChangesNothing()
    {
        var original = MinimalPdfFactory.BlankPage();

        var indice = PdfStamping.MoveImage(original, 0, 300, 300, 10, 10, out var resultado);

        Assert.Equal(-1, indice);
        Assert.Same(original, resultado);
    }
}
