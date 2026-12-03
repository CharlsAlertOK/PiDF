using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

[Collection("PDFium")]
public sealed class PdfTextTests
{
    private static byte[] Document => MinimalPdfFactory.TextDocument(
        "Hola mundo",
        "La etiqueta de 4x6 va dentro de la hoja",
        "Segunda linea con la palabra etiqueta");

    [Fact]
    public void ExtractsPageText()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        Assert.Contains("Hola mundo", layout.Text, StringComparison.Ordinal);
        Assert.Contains("Segunda linea", layout.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void CharBoxesAreInDisplaySpace()
    {
        using var document = PdfiumDocument.Load(Document);
        using var page = document.LoadPage(0);
        var layout = page.OpenText().CreateLayout();

        var index = layout.Text.IndexOf("Hola", StringComparison.Ordinal);
        Assert.True(index >= 0);

        var box = layout.BoxAt(index);

        // El texto empieza en (72, 700) en coordenadas PDF (origen abajo). Con origen
        // arriba queda a 792 - 700 = 92 pt del borde superior.
        Assert.InRange(box.Left, 70, 74);
        Assert.InRange(box.Top, 80, 100);
        Assert.True(box.Width > 0, "El recuadro del carácter está vacío.");
        Assert.True(box.Right < page.Width);
    }

    [Fact]
    public void HitTestFindsTheClickedCharacter()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        var index = layout.Text.IndexOf("mundo", StringComparison.Ordinal);
        Assert.True(index >= 0);

        var box = layout.BoxAt(index);
        var hit = layout.IndexAt(box.CenterX, box.CenterY);

        Assert.InRange(hit, index, index + 4);
        Assert.Equal('m', layout.Text[hit]);
    }

    [Fact]
    public void HitTestReturnsMinusOneFarFromText()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        // Esquina inferior derecha, lejos de cualquier línea.
        Assert.Equal(-1, layout.IndexAt(600, 780));
    }

    [Fact]
    public void SelectionRectanglesCoverEachLine()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        var start = layout.Text.IndexOf("Hola", StringComparison.Ordinal);
        var rectangles = layout.Rectangles(start, 40);

        Assert.NotEmpty(rectangles);
        Assert.All(rectangles, rectangle => Assert.True(rectangle.Width > 0 && rectangle.Height > 0));

        // Un rango que cruza dos líneas debe dar al menos dos recuadros.
        var crossing = layout.Text.IndexOf("hoja", StringComparison.Ordinal);
        Assert.True(crossing > start);
        Assert.True(layout.Rectangles(start, crossing - start).Count >= 2);
    }

    [Fact]
    public void FindsMatchesIgnoringCase()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        var matches = layout.Find("ETIQUETA");
        Assert.Equal(2, matches.Count);
        Assert.All(matches, match => Assert.Equal(8, match.Length));
    }

    [Fact]
    public void FindRespectsCaseAndWholeWord()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        Assert.Equal(2, layout.Find("etiqueta", matchCase: true).Count);
        Assert.Empty(layout.Find("Etiqueta", matchCase: true));

        // "4x6" aparece una vez y "mundo" una vez como palabra completa.
        Assert.Single(layout.Find("mundo", wholeWord: true));
        Assert.Empty(layout.Find("mund", wholeWord: true));
        Assert.Single(layout.Find("mund"));
    }

    [Fact]
    public void DocumentSearchFindsEveryPage()
    {
        using var document = PdfiumDocument.Load(Document);
        var hits = document.Search("etiqueta", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, hits.Count);
        Assert.All(hits, hit => Assert.Equal(0, hit.PageIndex));
    }

    [Fact]
    public void WordAndLineSelection()
    {
        using var document = PdfiumDocument.Load(Document);
        var layout = document.GetTextLayout(0);

        var index = layout.Text.IndexOf("mundo", StringComparison.Ordinal);
        var word = layout.WordAt(index + 2);
        Assert.Equal("mundo", layout.GetText(word.Start, word.Length));

        var line = layout.LineAt(index);
        Assert.Equal("Hola mundo", layout.GetText(line.Start, line.Length));
    }

    [Fact]
    public void BlankPageHasEmptyLayout()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        var layout = document.GetTextLayout(0);

        Assert.Equal(string.Empty, layout.Text);
        Assert.Equal(0, layout.Count);
        Assert.Equal(-1, layout.IndexAt(100, 100));
    }
}
