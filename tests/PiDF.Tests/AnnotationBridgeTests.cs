using PiDF.Annotations;
using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>Del modelo de anotaciones al PDF, que es lo que usan la interfaz y el CLI.</summary>
public sealed class AnnotationBridgeTests
{
    [Fact]
    public void ColorsAreSplitFromHex()
    {
        Assert.Equal(((byte)255, (byte)0, (byte)0), AnnotationBridge.DescomponerColor("#FF0000"));
        Assert.Equal(((byte)18, (byte)52, (byte)86), AnnotationBridge.DescomponerColor("#123456"));
        Assert.Equal(((byte)0, (byte)128, (byte)255), AnnotationBridge.DescomponerColor("#8000 80FF".Replace(" ", string.Empty)));

        // Un color raro no rompe nada: se usa el amarillo de resaltado.
        Assert.Equal(((byte)255, (byte)212, (byte)0), AnnotationBridge.DescomponerColor("azul"));
    }

    [Fact]
    public void EachAnnotationGoesToItsPage()
    {
        var original = MinimalPdfFactory.MultiPage(2);

        byte[] guardado;
        using (var documento = PdfiumDocument.Load(original))
        {
            var anotaciones = new[]
            {
                new Annotation { Page = 0, Kind = AnnotationKind.Highlight, Rect = new AnnotationRect(10, 10, 100, 30), Color = "#FFD400" },
                new Annotation { Page = 1, Kind = AnnotationKind.Square, Rect = new AnnotationRect(20, 20, 120, 80), Color = "#FF0000" },
                new Annotation { Page = 1, Kind = AnnotationKind.Note, Rect = new AnnotationRect(30, 30, 50, 50), Contents = "Ojo aquí" },
                // Página que no existe: se descarta sin romper.
                new Annotation { Page = 9, Kind = AnnotationKind.Square, Rect = new AnnotationRect(0, 0, 10, 10) },
            };

            Assert.Equal(3, AnnotationBridge.Apply(documento, anotaciones));
            guardado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(guardado);

        using var pagina0 = releido.LoadPage(0);
        using var pagina1 = releido.LoadPage(1);

        Assert.Equal(1, pagina0.AnnotationCount);
        Assert.Equal(2, pagina1.AnnotationCount);
    }

    [Fact]
    public void AStrokeKeepsItsPoints()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());

        var trazo = new Annotation
        {
            Page = 0,
            Kind = AnnotationKind.Ink,
            Rect = new AnnotationRect(10, 10, 90, 90),
            Color = "#0000FF",
            Points = [new AnnotationPoint(10, 10), new AnnotationPoint(50, 50), new AnnotationPoint(90, 90)],
        };

        Assert.Equal(1, AnnotationBridge.Apply(documento, [trazo]));

        using var pagina = documento.LoadPage(0);
        Assert.Contains(15, pagina.GetAnnotationSubtypes());
    }
}
