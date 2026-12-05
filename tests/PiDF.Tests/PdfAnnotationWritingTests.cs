using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Las anotaciones se tienen que guardar dentro del PDF como anotaciones reales, para
/// que las vea cualquier lector (Adobe, Edge, Foxit…) y no solo πDF.
/// </summary>
[Collection("PDFium")]
public sealed class PdfAnnotationWritingTests
{
    [Fact]
    public void AnnotationsAreWrittenIntoThePdfAndSurviveSaving()
    {
        var original = MinimalPdfFactory.BlankPage();

        byte[] guardado;
        using (var documento = PdfiumDocument.Load(original))
        {
            using var pagina = documento.LoadPage(0);

            Assert.Equal(0, pagina.AnnotationCount);

            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec(
                "Highlight", 72, 600, 300, 620, 255, 212, 0, Contents: "Revisar esta cláusula")));

            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec("Square", 100, 400, 250, 500, 255, 0, 0)));

            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec(
                "Ink", 50, 300, 150, 350, 0, 0, 255, Ink: [(50, 300), (100, 330), (150, 350)])));

            Assert.Equal(3, pagina.AnnotationCount);

            guardado = documento.SaveBytes();
        }

        // Al volver a abrirlo, las tres siguen ahí y con su tipo.
        using var releido = PdfiumDocument.Load(guardado);
        using var primera = releido.LoadPage(0);

        Assert.Equal(3, primera.AnnotationCount);
        Assert.Contains(9, primera.GetAnnotationSubtypes());   // Highlight
        Assert.Contains(5, primera.GetAnnotationSubtypes());   // Square
        Assert.Contains(15, primera.GetAnnotationSubtypes());  // Ink
    }

    [Fact]
    public void AnUnknownKindIsRejectedInsteadOfCrashing()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        using var pagina = documento.LoadPage(0);

        Assert.False(pagina.AddAnnotation(new PdfAnnotSpec("Inventada", 0, 0, 10, 10, 0, 0, 0)));
        Assert.Equal(0, pagina.AnnotationCount);
    }

    /// <summary>
    /// PDFium no genera la apariencia de una anotación creada por API (comprobado: la de
    /// resaltar queda en el archivo pero no se pinta), así que las marcas se dibujan dentro
    /// del contenido. Este test vigila que se vean de verdad al renderizar.
    /// </summary>
    [Theory]
    [InlineData(PdfStamping.PageMark.Highlight)]
    [InlineData(PdfStamping.PageMark.Box)]
    [InlineData(PdfStamping.PageMark.Underline)]
    [InlineData(PdfStamping.PageMark.StrikeOut)]
    public void PageMarksAreVisibleWhenThePageIsRendered(PdfStamping.PageMark mark)
    {
        const int ancho = 306;
        const int alto = 396;

        // La página de origen está en blanco: cualquier píxel con color es la marca.
        var marcado = PdfStamping.Mark(
            MinimalPdfFactory.BlankPage(),
            new EditArea(0, 72, 120, 300, 200),
            mark,
            220,
            20,
            60,
            strokeWidth: 6);

        using var documento = PdfiumDocument.Load(marcado);
        using var pagina = documento.LoadPage(0);

        var pixeles = new byte[ancho * alto * 4];
        pagina.RenderPage(pixeles, ancho, alto, ancho * 4);

        var pintados = 0;
        for (var i = 0; i < pixeles.Length; i += 4)
        {
            if (pixeles[i] < 235 || pixeles[i + 1] < 235 || pixeles[i + 2] < 235)
            {
                pintados++;
            }
        }

        Assert.True(pintados > 100, $"«{mark}» no se ve: solo {pintados} píxeles pintados.");
    }

    [Fact]
    public void AHighlightKeepsTheTextUnderneathReadable()    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var marcado = PdfStamping.Mark(
            original,
            new EditArea(0, 60, 640, 480, 700),
            PdfStamping.PageMark.Highlight,
            255,
            212,
            0);

        using var documento = PdfiumDocument.Load(marcado);

        // El texto sigue ahí: el resaltado es una capa translúcida, no un tapado.
        Assert.Contains("Contrato", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
    }
}
