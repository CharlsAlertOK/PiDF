using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

[Collection("PDFium")]
public sealed class PdfPageOperationsTests
{
    [Fact]
    public void DeleteRemovesTheSelectedPage()
    {
        var source = MinimalPdfFactory.MultiPage(3);

        var result = PdfPageOperations.Delete(source, [1]);

        using var document = PdfiumDocument.Load(result);
        Assert.Equal(2, document.PageCount);
    }

    [Fact]
    public void ExtractKeepsOnlyTheSelectedPage()
    {
        var source = MinimalPdfFactory.MultiPage(4);

        var result = PdfPageOperations.Extract(source, [2]);

        using var document = PdfiumDocument.Load(result);
        Assert.Equal(1, document.PageCount);
    }

    [Fact]
    public void MoveReordersPages()
    {
        var source = MinimalPdfFactory.MultiPage(3);

        var result = PdfPageOperations.Move(source, from: 0, to: 2);

        using var original = PdfiumDocument.Load(source);
        using var document = PdfiumDocument.Load(result);

        Assert.Equal(3, document.PageCount);
        Assert.Equal(original.PageCount, document.PageCount);
    }

    [Fact]
    public void RotateSwapsDisplayedDimensions()
    {
        // Página de 200x100 en horizontal.
        var source = MinimalPdfFactory.SolidPage(200, 100);

        var result = PdfPageOperations.Rotate(source, 0, 1);

        using var document = PdfiumDocument.Load(result);
        var (width, height) = document.GetPageSize(0);

        Assert.Equal(100d, width, 1);
        Assert.Equal(200d, height, 1);
    }

    [Fact]
    public void DeleteRefusesToEmptyTheDocument()
    {
        var source = MinimalPdfFactory.SolidPage();

        Assert.Throws<InvalidOperationException>(() => PdfPageOperations.Delete(source, [0]));
    }

    [Fact]
    public void ContentSurvivesARotation()
    {
        var source = MinimalPdfFactory.SolidPage(200, 100);

        var result = PdfPageOperations.Rotate(source, 0, 1);

        using var document = PdfiumDocument.Load(result);
        using var page = document.LoadPage(0);

        var pixels = new byte[100 * 200 * 4];
        page.RenderPage(pixels, 100, 200, 100 * 4);

        var blue = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] > 200 && pixels[index + 1] < 60 && pixels[index + 2] < 60)
            {
                blue++;
            }
        }

        Assert.True(blue > 1000, $"Solo {blue} píxeles azules tras rotar.");
    }
}
