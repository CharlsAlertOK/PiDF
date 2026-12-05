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
}
