using PiDF.Labels;

namespace PiDF.Tests;

public sealed class LabelSelectionTests
{
    private static readonly LabelSize FourBySix = LabelSize.FourBySix;

    [Fact]
    public void SnapsToLabelAspectWhenEnabled()
    {
        var drag = new PdfRect(100, 100, 200, 200);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: true, pageWidth: 612, pageHeight: 792);

        Assert.Equal(2d / 3d, result.Aspect, 3);
    }

    [Fact]
    public void KeepsFreeFormWhenSnapIsDisabled()
    {
        var drag = new PdfRect(100, 100, 200, 200);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: false, pageWidth: 612, pageHeight: 792);

        Assert.Equal(200, result.Width, 3);
        Assert.Equal(200, result.Height, 3);
    }

    [Fact]
    public void LandscapeSelectionKeepsLandscapeProportion()
    {
        var drag = new PdfRect(100, 100, 300, 150);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: true, pageWidth: 792, pageHeight: 612);

        Assert.True(result.Aspect > 1, $"Se esperaba apaisado y se obtuvo {result.Aspect:0.###}");
        Assert.Equal(1.5, result.Aspect, 3);
    }

    [Fact]
    public void NeverExceedsThePage()
    {
        var drag = new PdfRect(400, 480, 200, 300);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: true, pageWidth: 612, pageHeight: 792);

        Assert.True(result.X >= 0);
        Assert.True(result.Y >= 0);
        Assert.True(result.Right <= 612 + 0.001);
        Assert.True(result.Bottom <= 792 + 0.001);
        Assert.Equal(2d / 3d, result.Aspect, 3);
    }

    [Fact]
    public void DragBeyondThePageIsCroppedNotDistorted()
    {
        // Arrastre que se sale por la derecha y por abajo.
        var drag = new PdfRect(500, 700, 300, 300);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: true, pageWidth: 612, pageHeight: 792);

        Assert.True(result.X >= 0, $"X = {result.X}");
        Assert.True(result.Y >= 0, $"Y = {result.Y}");
        Assert.True(result.Right <= 612 + 0.001, $"Right = {result.Right}");
        Assert.True(result.Bottom <= 792 + 0.001, $"Bottom = {result.Bottom}");
        Assert.True(result.Width > 0 && result.Height > 0);

        // La proporción se mantiene en cualquier orientación válida (2:3 o 3:2).
        var aspect = result.Aspect;
        Assert.True(
            Math.Abs(aspect - (2d / 3d)) < 0.01 || Math.Abs(aspect - 1.5) < 0.01,
            $"Proporción inesperada: {aspect:0.###}");
    }

    [Fact]
    public void EmptySelectionProducesNothing()
    {
        var result = LabelSelection.Resolve(default, FourBySix, true, 612, 792);

        Assert.True(result.IsEmpty);
    }

    [Fact]
    public void SelectionInsideThePageKeepsItsCentre()
    {
        var drag = new PdfRect(200, 200, 120, 120);

        var result = LabelSelection.Resolve(drag, FourBySix, snapToLabel: true, pageWidth: 612, pageHeight: 792);

        Assert.Equal(drag.X + (drag.Width / 2), result.X + (result.Width / 2), 1);
        Assert.Equal(drag.Y + (drag.Height / 2), result.Y + (result.Height / 2), 1);
    }
}
