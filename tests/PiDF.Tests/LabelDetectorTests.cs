using PiDF.Labels;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

[Collection("PDFium")]
public sealed class LabelDetectorTests
{
    [Fact]
    public void DetectsSingleLabelOnSheet()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.SheetWithLabel());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        var label = Assert.Single(labels);
        Assert.Equal(0, label.PageIndex);

        // La etiqueta mide 4×6 pulgadas: 288×432 pt.
        Assert.InRange(label.CropRect.Aspect, 0.655, 0.679);
        Assert.InRange(label.CropRect.X, 88, 112);
        Assert.InRange(label.CropRect.Y, 108, 132);
        Assert.InRange(label.CropRect.Width, 282, 330);
    }

    [Fact]
    public void DetectsTwoLabelsSideBySide()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.SheetWithTwoLabels());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, labels.Count);
        Assert.All(labels, label => Assert.InRange(label.CropRect.Aspect, 0.655, 0.679));

        // Orden de lectura: la de la izquierda primero.
        Assert.True(labels[0].CropRect.X < labels[1].CropRect.X);
    }

    [Fact]
    public void ExactLabelPageIsTheWholePage()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.ExactLabelPage());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        var label = Assert.Single(labels);
        Assert.Equal(LabelDetectionKind.WholePage, label.Kind);
        Assert.Equal(288, label.CropRect.Width, 1);
        Assert.Equal(432, label.CropRect.Height, 1);
    }

    [Fact]
    public void TextPageIsNotALabel()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.TextPage());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(labels);
    }

    [Fact]
    public void TextColumnsPageHasNoLabels()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.TextColumnsPage());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(labels);
    }

    [Fact]
    public void BlankPageHasNoLabels()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(labels);
    }

    [Fact]
    public void ExtractionProducesExactLabelSize()
    {
        var source = MinimalPdfFactory.SheetWithLabel();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);
        var pdf = LabelExtractor.CreateDocument(source, labels);

        using var result = PdfiumDocument.Load(pdf);
        Assert.Equal(1, result.PageCount);

        var (width, height) = result.GetPageSize(0);
        Assert.Equal(288, width, 1);
        Assert.Equal(432, height, 1);
    }

    [Fact]
    public void ExtractionPreservesContent()
    {
        var source = MinimalPdfFactory.SheetWithLabel();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);
        var pdf = LabelExtractor.CreateDocument(source, labels);

        using var result = PdfiumDocument.Load(pdf);
        using var page = result.LoadPage(0);

        var width = 288;
        var height = 432;
        var pixels = new byte[width * height * 4];
        page.RenderPage(pixels, width, height, width * 4);

        // Debe haber contenido oscuro dentro de la etiqueta extraída.
        var dark = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] < 100 && pixels[index + 1] < 100 && pixels[index + 2] < 100)
            {
                dark++;
            }
        }

        Assert.True(dark > 200, $"Solo {dark} píxeles oscuros: el recorte quedó vacío.");
    }

    [Fact]
    public void ExtractionCanKeepOriginalScale()
    {
        // Etiqueta dibujada a 200×300 pt: el recorte conserva ese tamaño.
        var source = MinimalPdfFactory.SheetWithLabel(labelWidth: 200, labelHeight: 300);

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);
        var label = Assert.Single(labels);
        Assert.InRange(label.CropRect.Width, 195, 205);

        var keepScale = LabelExtractor.CreateDocument(
            source,
            labels,
            new LabelExportOptions { CropMode = LabelCropMode.KeepOriginalScale });

        using (var result = PdfiumDocument.Load(keepScale))
        {
            var (width, height) = result.GetPageSize(0);
            Assert.InRange(width, 195, 205);
            Assert.InRange(width / height, 0.655, 0.679);
        }

        var exact = LabelExtractor.CreateDocument(
            source,
            labels,
            new LabelExportOptions { CropMode = LabelCropMode.ExactLabelSize });

        using (var result = PdfiumDocument.Load(exact))
        {
            var (width, height) = result.GetPageSize(0);
            Assert.Equal(288, width, 1);
            Assert.Equal(432, height, 1);
        }
    }

    [Fact]
    public void CropPageKeepsExactlyTheMarkedZone()
    {
        var source = MinimalPdfFactory.SheetWithLabel(labelWidth: 200, labelHeight: 300);

        var pdf = LabelExtractor.CropPage(source, 0, new PdfRect(90, 110, 200, 300));

        using var result = PdfiumDocument.Load(pdf);
        Assert.Equal(1, result.PageCount);

        var (width, height) = result.GetPageSize(0);
        Assert.Equal(200, width, 1);
        Assert.Equal(300, height, 1);

        using var page = result.LoadPage(0);
        var pixels = new byte[200 * 300 * 4];
        page.RenderPage(pixels, 200, 300, 200 * 4);

        var dark = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] < 100 && pixels[index + 1] < 100 && pixels[index + 2] < 100)
            {
                dark++;
            }
        }

        Assert.True(dark > 200, $"Solo {dark} píxeles oscuros: el recorte quedó vacío.");
    }

    [Fact]
    public void CropPageRejectsAnEmptyZone()
    {
        var source = MinimalPdfFactory.SheetWithLabel();

        Assert.Throws<ArgumentException>(() => LabelExtractor.CropPage(source, 0, new PdfRect(100, 100, 0, 50)));
    }

    [Fact]
    public void TwoLabelsProduceTwoPagesInOneDocument()
    {
        var source = MinimalPdfFactory.SheetWithTwoLabels();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);
        var pdf = LabelExtractor.CreateDocument(source, labels);

        using var result = PdfiumDocument.Load(pdf);
        Assert.Equal(2, result.PageCount);
        Assert.Equal(288, result.GetPageSize(0).Width, 1);
        Assert.Equal(288, result.GetPageSize(1).Width, 1);
    }

    [Fact]
    public void SeparateDocumentsProduceOnePageEach()
    {
        var source = MinimalPdfFactory.SheetWithTwoLabels();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        var documents = LabelExtractor.CreateSeparateDocuments(source, labels);
        Assert.Equal(2, documents.Count);

        foreach (var pdf in documents)
        {
            using var result = PdfiumDocument.Load(pdf);
            Assert.Equal(1, result.PageCount);
        }
    }

    [Fact]
    public void DetectsLabelOnRotatedPage()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.RotatedSheetWithLabel());
        using var page = document.LoadPage(0);

        // PDFium informa del tamaño tal y como se muestra (girado).
        Assert.True(
            page.Width > page.Height,
            $"Se esperaba un tamaño mostrado 792×612 y se obtuvo {page.Width}×{page.Height}.");

        var labels = LabelDetector.DetectPage(document, 0);
        var label = Assert.Single(labels);

        // Al girar la página, la etiqueta se ve apaisada: 6×4 pulgadas.
        Assert.InRange(label.CropRect.Aspect, 1.47, 1.53);
    }

    [Fact]
    public void LandscapeLabelWithWatermarkIsDetectedAndRotatedToPortrait()
    {
        var source = MinimalPdfFactory.SheetWithLandscapeLabelAndWatermark();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        var label = Assert.Single(labels);
        Assert.Equal(LabelDetectionKind.Block, label.Kind);

        // La marca de agua no debe estirar el bloque: la etiqueta es apaisada.
        Assert.InRange(label.InkRect.Aspect, 1.3, 1.45);

        var pdf = LabelExtractor.CreateDocument(source, labels);

        using var result = PdfiumDocument.Load(pdf);
        var (width, height) = result.GetPageSize(0);

        // La página de salida siempre es 4×6 vertical, aunque la etiqueta venga girada.
        Assert.Equal(288, width, 1);
        Assert.Equal(432, height, 1);

        // La franja que estaba a la izquierda del recorte debe quedar abajo.
        Assert.True(RowDarkFraction(result, 0, 395, 412) > 0.5, "La franja no quedó en la parte inferior.");
        Assert.True(RowDarkFraction(result, 0, 0, 12) < 0.05, "El borde superior no debería tener contenido.");
    }

    [Fact]
    public void RotationCanBeDisabledToKeepTheLandscapePage()
    {
        var source = MinimalPdfFactory.SheetWithLandscapeLabelAndWatermark();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);

        var pdf = LabelExtractor.CreateDocument(
            source,
            labels,
            new LabelExportOptions { RotateToFitLabel = false });

        using var result = PdfiumDocument.Load(pdf);
        var (width, height) = result.GetPageSize(0);

        Assert.Equal(432, width, 1);
        Assert.Equal(288, height, 1);
    }

    private static double RowDarkFraction(PdfiumDocument document, int pageIndex, int fromRow, int toRow)
    {
        using var page = document.LoadPage(pageIndex);

        var width = (int)Math.Round(page.Width);
        var height = (int)Math.Round(page.Height);
        var pixels = new byte[width * height * 4];
        page.RenderPage(pixels, width, height, width * 4);

        var dark = 0;
        var total = 0;

        for (var y = fromRow; y < toRow; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = ((y * width) + x) * 4;
                total++;
                if (pixels[offset] < 100)
                {
                    dark++;
                }
            }
        }

        return total == 0 ? 0 : (double)dark / total;
    }

    [Fact]
    public void RotatedPageExtractionProducesExactLabelSize()    {
        var source = MinimalPdfFactory.RotatedSheetWithLabel();

        using var document = PdfiumDocument.Load(source);
        var labels = LabelDetector.DetectDocument(document, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotEmpty(labels);

        var pdf = LabelExtractor.CreateDocument(source, labels);

        using var result = PdfiumDocument.Load(pdf);
        var (width, height) = result.GetPageSize(0);

        // La etiqueta girada se extrae apaisada, conservando el tamaño 4×6.
        Assert.Equal(432, Math.Max(width, height), 1);
        Assert.Equal(288, Math.Min(width, height), 1);

        using var page = result.LoadPage(0);
        var pixelWidth = (int)width;
        var pixelHeight = (int)height;
        var pixels = new byte[pixelWidth * pixelHeight * 4];
        page.RenderPage(pixels, pixelWidth, pixelHeight, pixelWidth * 4);

        var dark = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index] < 100)
            {
                dark++;
            }
        }

        Assert.True(dark > 200, $"Solo {dark} píxeles oscuros en la etiqueta girada.");
    }
}
