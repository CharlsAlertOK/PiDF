using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Escribir contenido dentro de una página existente. Estas pruebas son la garantía de que
/// PDFium aplica de verdad los cambios al guardar: si dejan de pasar, marcas de agua,
/// numeración, sellos, firmas y redacción dejarían de funcionar en silencio.
/// </summary>
[Collection("PDFium")]
public sealed class PageContentTests
{
    [Fact]
    public void TextWrittenIntoThePageSurvivesSaving()
    {
        byte[] guardado;

        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage()))
        {
            using var pagina = documento.LoadPage(0);

            Assert.True(PdfPageContent.AddText(
                pagina, "PiDF marca de agua", pagina.Width / 2, pagina.Height / 2, 36, 200, 30, 30, 60, 45));

            guardado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(guardado);
        using var paginaReleida = releido.LoadPage(0);

        Assert.True(PdfPageContent.CountObjects(paginaReleida) > 0);

        var texto = releido.GetTextLayout(0).Text;
        Assert.Contains("PiDF", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void TextIsCenteredWhereItIsAsked()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        using var pagina = documento.LoadPage(0);

        Assert.True(PdfPageContent.AddText(pagina, "CENTRADO", 200, 500, 40, 0, 0, 0));

        var bounds = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(bounds);

        var centerX = (bounds.Value.Left + bounds.Value.Right) / 2;
        var centerY = (bounds.Value.Bottom + bounds.Value.Top) / 2;

        Assert.InRange(centerX, 195, 205);
        Assert.InRange(centerY, 495, 505);
    }

    [Fact]
    public void InvisibleTextInABoxCanBeExtractedButDoesNotPaint()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(200, 100));
        using var pagina = documento.LoadPage(0);

        // Página en blanco: 200×100 pt → 200×100 px a 72 ppp.
        var antes = new byte[200 * 100 * 4];
        pagina.RenderPage(antes, 200, 100, 200 * 4);

        Assert.True(PdfPageContent.AddTextInBox(pagina, "Hola mundo", 20, 40, 180, 60));

        var despues = new byte[200 * 100 * 4];
        pagina.RenderPage(despues, 200, 100, 200 * 4);

        Assert.Equal(antes, despues);
        Assert.Contains("Hola mundo", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TextInABoxFillsTheWidthAsked()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(400, 200));
        using var pagina = documento.LoadPage(0);

        Assert.True(PdfPageContent.AddTextInBox(pagina, "Palabra", 50, 100, 350, 130));

        var bounds = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(bounds);
        Assert.InRange(bounds.Value.Left, 49, 51);
        Assert.InRange(bounds.Value.Right, 349, 351);
    }

    [Fact]
    public void RedactingAnAreaRemovesTheTextInsideIt()
    {
        byte[] guardado;

        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.TextPage()))
        {
            using var pagina = documento.LoadPage(0);

            var antes = PdfPageContent.CountObjects(pagina);
            Assert.True(antes > 0);

            var eliminados = PdfPageContent.RemoveObjectsInArea(pagina, 0, 0, pagina.Width, pagina.Height);
            Assert.True(eliminados > 0);

            guardado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(guardado);
        Assert.Equal(0, PdfPageContent.CountObjects(releido.LoadPage(0)));
    }
}
