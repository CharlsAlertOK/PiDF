using PiDF.Annotations;

namespace PiDF.Tests;

/// <summary>Anotaciones y su viaje de ida y vuelta por XFDF.</summary>
public sealed class AnnotationTests
{
    private static Annotation Resaltado() => new()
    {
        Id = "abc123",
        Page = 2,
        Kind = AnnotationKind.Highlight,
        Rect = new AnnotationRect(72.5, 640, 300, 660),
        Color = "#FFD400",
        Author = "Carlos",
        Contents = "Revisar esta cláusula",
        CreatedAt = new DateTimeOffset(2026, 12, 4, 12, 30, 0, TimeSpan.Zero),
    };

    [Fact]
    public void WritingXfdfKeepsTheImportantData()
    {
        var texto = Xfdf.Write([Resaltado()]);

        Assert.Contains("highlight", texto, StringComparison.Ordinal);
        Assert.Contains("page=\"2\"", texto, StringComparison.Ordinal);
        Assert.Contains("rect=\"72.5,640,300,660\"", texto, StringComparison.Ordinal);
        Assert.Contains("#FFD400", texto, StringComparison.Ordinal);
        Assert.Contains("Revisar esta cláusula", texto, StringComparison.Ordinal);
        Assert.Contains("D:20261204123000Z", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingBackGivesTheSameAnnotation()
    {
        var original = Resaltado();

        var leidas = Xfdf.Read(Xfdf.Write([original]));

        var copia = Assert.Single(leidas);
        Assert.Equal(original.Id, copia.Id);
        Assert.Equal(original.Page, copia.Page);
        Assert.Equal(original.Kind, copia.Kind);
        Assert.Equal(original.Rect, copia.Rect);
        Assert.Equal(original.Color, copia.Color);
        Assert.Equal(original.Author, copia.Author);
        Assert.Equal(original.Contents, copia.Contents);
        Assert.Equal(original.CreatedAt, copia.CreatedAt);
    }

    [Fact]
    public void InkStrokesSurviveTheRoundTrip()
    {
        var trazo = new Annotation
        {
            Page = 0,
            Kind = AnnotationKind.Ink,
            Rect = new AnnotationRect(10, 10, 60, 60),
            Color = "#FF0000",
            Points = [new AnnotationPoint(10, 10), new AnnotationPoint(20.5, 30.25), new AnnotationPoint(60, 60)],
        };

        var copia = Assert.Single(Xfdf.Read(Xfdf.Write([trazo])));

        Assert.Equal(AnnotationKind.Ink, copia.Kind);
        Assert.Equal(3, copia.Points.Count);
        Assert.Equal(new AnnotationPoint(20.5, 30.25), copia.Points[1]);
    }

    [Fact]
    public void AllTheKindsRoundTrip()
    {
        // XFDF no tiene «flecha»: se guarda como línea, igual que hace Adobe.
        var todas = Enum.GetValues<AnnotationKind>()
            .Select((kind, i) => new Annotation
            {
                Page = i,
                Kind = kind,
                Rect = new AnnotationRect(0, 0, 100, 20),
            })
            .ToList();

        var leidas = Xfdf.Read(Xfdf.Write(todas));

        Assert.Equal(todas.Count, leidas.Count);
        foreach (var original in todas)
        {
            var esperado = original.Kind == AnnotationKind.Arrow ? AnnotationKind.Line : original.Kind;
            Assert.Contains(leidas, leida => leida.Kind == esperado && leida.Page == original.Page);
        }
    }

    [Fact]
    public void ReadingAnEmptyOrStrangeXfdfDoesNotBlowUp()
    {
        Assert.Empty(Xfdf.Read("<xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><annots /></xfdf>"));
        Assert.Empty(Xfdf.Read("<xfdf xmlns=\"http://ns.adobe.com/xfdf/\"><annots><square rect=\"malo\" /></annots></xfdf>"));
    }

    [Fact]
    public void RectanglesAreBuiltWhateverTheOrderOfThePoints()
    {
        var rect = AnnotationRect.FromPoints(300, 100, 100, 200);

        Assert.Equal(new AnnotationRect(100, 100, 300, 200), rect);
        Assert.Equal(200, rect.Width);
        Assert.Equal(100, rect.Height);
        Assert.False(rect.IsEmpty);
    }

    [Fact]
    public void SavingAndLoadingAFileOnDisk()
    {
        var ruta = Path.Combine(Path.GetTempPath(), $"pidf-{Guid.NewGuid():N}.xfdf");
        try
        {
            Xfdf.Save(ruta, [Resaltado()]);

            var leidas = Xfdf.Load(ruta);

            Assert.True(File.Exists(ruta));
            Assert.Equal("Revisar esta cláusula", Assert.Single(leidas).Contents);
        }
        finally
        {
            File.Delete(ruta);
        }
    }
}
