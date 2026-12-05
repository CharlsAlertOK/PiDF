using PiDF.Annotations;
using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Las anotaciones tienen que poder salir del PDF (a XFDF), volver a entrar y quedar igual.
/// Es lo que permite revisar un documento en otro lector o pasar los comentarios a un compañero.
/// </summary>
[Collection("PDFium")]
public sealed class XfdfRoundTripTests
{
    [Fact]
    public void ReadingAPdfReturnsItsAnnotations()
    {
        var original = WithAnnotations(out var expected);

        using var documento = PdfiumDocument.Load(original);
        var leidas = AnnotationBridge.Read(documento);

        Assert.Equal(expected, leidas.Count);

        var resaltado = Assert.Single(leidas, a => a.Kind == AnnotationKind.Highlight);
        Assert.Equal("#FFD400", resaltado.Color.ToUpperInvariant());
        Assert.Equal("Revisar esta cláusula", resaltado.Contents);
        Assert.Equal("Carlos", resaltado.Author);

        var tinta = Assert.Single(leidas, a => a.Kind == AnnotationKind.Ink);
        Assert.Equal(3, tinta.Points.Count);
    }

    [Fact]
    public void AnnotationsSurviveAWholeRoundTrip()
    {
        var original = WithAnnotations(out var expected);

        IReadOnlyList<Annotation> leidas;
        using (var documento = PdfiumDocument.Load(original))
        {
            leidas = AnnotationBridge.Read(documento);
        }

        var xfdf = Xfdf.Write(leidas);
        Assert.Contains("<xfdf", xfdf, StringComparison.OrdinalIgnoreCase);

        var recuperadas = Xfdf.Read(xfdf);
        Assert.Equal(expected, recuperadas.Count);

        // Y al escribirlas en un PDF nuevo siguen estando.
        byte[] copia;
        using (var limpio = PdfiumDocument.Load(MinimalPdfFactory.BlankPage()))
        {
            AnnotationBridge.Apply(limpio, recuperadas);
            copia = limpio.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(copia);
        var finales = AnnotationBridge.Read(releido);

        Assert.Equal(expected, finales.Count);
        Assert.Contains(finales, a => a.Kind == AnnotationKind.Highlight && a.Contents == "Revisar esta cláusula");
        Assert.Contains(finales, a => a.Kind == AnnotationKind.Ink && a.Points.Count == 3);
    }

    /// <summary>Crea un PDF con un resaltado, un recuadro y un trazo de tinta.</summary>
    private static byte[] WithAnnotations(out int count)
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        using var pagina = documento.LoadPage(0);

        pagina.AddAnnotation(new PdfAnnotSpec(
            "Highlight", 72, 600, 300, 620, 255, 212, 0,
            Contents: "Revisar esta cláusula", Author: "Carlos"));

        pagina.AddAnnotation(new PdfAnnotSpec("Square", 100, 400, 250, 500, 200, 30, 30));

        pagina.AddAnnotation(new PdfAnnotSpec(
            "Ink", 50, 300, 150, 350, 0, 0, 255,
            Ink: [(50, 300), (100, 330), (150, 350)]));

        count = 3;
        return documento.SaveBytes();
    }
}
