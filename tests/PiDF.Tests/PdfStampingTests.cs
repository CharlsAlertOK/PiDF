using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Marcas de agua, numeración y redacción. Lo importante no es que la llamada devuelva
/// <c>true</c>, sino que el cambio esté de verdad dentro del archivo guardado.
/// </summary>
[Collection("PDFium")]
public sealed class PdfStampingTests
{
    [Fact]
    public void WatermarkIsWrittenIntoEveryPage()
    {
        var original = MinimalPdfFactory.TextPages("Primera página", "Segunda página");
        var result = PdfStamping.AddWatermark(original, new WatermarkOptions { Text = "COPIA" });

        using var document = PdfiumDocument.Load(result);

        Assert.Equal(2, document.PageCount);
        for (var index = 0; index < document.PageCount; index++)
        {
            Assert.Contains("COPIA", document.GetTextLayout(index).Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WatermarkOnlyTouchesThePagesAsked()
    {
        var original = MinimalPdfFactory.TextPages("Primera", "Segunda");
        var result = PdfStamping.AddWatermark(
            original,
            new WatermarkOptions { Text = "BORRADOR", Pages = [1] });

        using var document = PdfiumDocument.Load(result);

        Assert.DoesNotContain("BORRADOR", document.GetTextLayout(0).Text, StringComparison.Ordinal);
        Assert.Contains("BORRADOR", document.GetTextLayout(1).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void PageNumbersUseTheChosenFormat()
    {
        var original = MinimalPdfFactory.TextPages("uno", "dos", "tres");
        var result = PdfStamping.AddPageNumbers(
            original, new PageNumberOptions { Format = "Página {n} de {total}" });

        using var document = PdfiumDocument.Load(result);

        Assert.Contains("Página 1 de 3", document.GetTextLayout(0).Text, StringComparison.Ordinal);
        Assert.Contains("Página 3 de 3", document.GetTextLayout(2).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactionRemovesTheTextForGood()
    {
        var original = MinimalPdfFactory.TextDocument("Carlos Pérez", "Cuenta 1234");

        using (var antes = PdfiumDocument.Load(original))
        {
            Assert.Contains("Carlos", antes.GetTextLayout(0).Text, StringComparison.Ordinal);
        }

        var removed = PdfStamping.Redact(
            original,
            [new RedactionArea(0, 0, 0, 612, 792)],
            out var result);

        Assert.True(removed > 0);

        using var despues = PdfiumDocument.Load(result);
        var texto = despues.GetTextLayout(0).Text;

        Assert.DoesNotContain("Carlos", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Cuenta", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void FlatteningLeavesNoEditableFormFields()
    {
        var original = MinimalPdfFactory.FormDocument();

        Assert.NotEmpty(PdfPageOperations.GetFormFields(original));

        var flattened = PdfStamping.FlattenForm(original, out var result);

        Assert.Equal(1, flattened);
        Assert.Empty(PdfPageOperations.GetFormFields(result));
    }

    [Fact]
    public void RedactionCoversTheHoleWithAnAnnotation()
    {
        var original = MinimalPdfFactory.TextDocument("Carlos Pérez");

        _ = PdfStamping.Redact(
            original,
            [new RedactionArea(0, 60, 640, 400, 680)],
            out var result);

        using var document = PdfiumDocument.Load(result);
        using var page = document.LoadPage(0);

        Assert.Equal(1, page.AnnotationCount);
        Assert.Contains(5, page.GetAnnotationSubtypes()); // Square
    }
}
