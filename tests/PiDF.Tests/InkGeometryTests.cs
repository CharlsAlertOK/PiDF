using PiDF.Annotations;

namespace PiDF.Tests;

public sealed class InkGeometryTests
{
    [Fact]
    public void BuildPutsTheFirstStrokeAtTheTop()
    {
        // Dos trazos horizontales: el primero se dibujó arriba y el segundo abajo.
        IReadOnlyList<IReadOnlyList<InkPoint>> trazos =
        [
            [new InkPoint(0, 0), new InkPoint(10, 0)],
            [new InkPoint(0, 10), new InkPoint(10, 10)],
        ];

        var anotaciones = InkGeometry.Build(2, trazos, left: 100, bottom: 200, width: 100, height: 50, color: "#111111");

        Assert.Equal(2, anotaciones.Count);
        Assert.All(anotaciones, anotacion =>
        {
            Assert.Equal(2, anotacion.Page);
            Assert.Equal(AnnotationKind.Ink, anotacion.Kind);
            Assert.Equal("#111111", anotacion.Color);
        });

        // La Y del PDF crece hacia arriba: el trazo de arriba tiene que acabar más alto.
        Assert.Equal(250, anotaciones[0].Rect.Bottom, 3);
        Assert.Equal(200, anotaciones[1].Rect.Bottom, 3);
        Assert.Equal(100, anotaciones[0].Rect.Left, 3);
        Assert.Equal(200, anotaciones[0].Rect.Right, 3);
    }

    [Fact]
    public void BuildSkipsStrokesWithASinglePoint()
    {
        IReadOnlyList<IReadOnlyList<InkPoint>> trazos =
        [
            [new InkPoint(5, 5)],
            [new InkPoint(0, 0), new InkPoint(1, 1)],
        ];

        var anotaciones = InkGeometry.Build(0, trazos, 0, 0, 10, 10, "#000000");

        Assert.Single(anotaciones);
    }

    [Fact]
    public void BuildReturnsNothingWhenThereAreNoStrokes()
    {
        var anotaciones = InkGeometry.Build(0, [], 0, 0, 10, 10, "#000000");

        Assert.Empty(anotaciones);
    }

    [Fact]
    public void ToTextAndFromTextKeepTheStrokes()
    {
        IReadOnlyList<IReadOnlyList<InkPoint>> trazos =
        [
            [new InkPoint(12.5, 4), new InkPoint(30, 18.25)],
            [new InkPoint(1, 2), new InkPoint(3, 4)],
        ];

        var texto = InkGeometry.ToText(trazos);
        var recuperados = InkGeometry.FromText(texto);

        Assert.Equal("12.5,4;30,18.3|1,2;3,4", texto);
        Assert.Equal(2, recuperados.Count);
        Assert.Equal(2, recuperados[0].Count);
        Assert.Equal(12.5, recuperados[0][0].X, 3);
        Assert.Equal(18.3, recuperados[0][1].Y, 1);
    }

    [Fact]
    public void FromTextReturnsNothingForEmptyText()
    {
        Assert.Empty(InkGeometry.FromText(null));
        Assert.Empty(InkGeometry.FromText("   "));
        Assert.Empty(InkGeometry.FromText("1,2"));
    }
}
