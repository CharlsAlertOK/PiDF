using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Las anotaciones se tienen que guardar dentro del PDF como anotaciones reales, para
/// que las vea cualquier lector (Adobe, Edge, Foxit…) y no solo πDF.
/// </summary>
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
}
