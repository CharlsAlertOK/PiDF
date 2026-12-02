using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

[Collection("PDFium")]
public sealed unsafe class PdfiumDocumentTests
{
    [Fact]
    public void Load_ReadsPageCountAndPageSize()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.SolidPage());

        Assert.Equal(1, document.PageCount);
        var (width, height) = document.GetPageSize(0);
        Assert.Equal(200d, width, 3);
        Assert.Equal(100d, height, 3);
    }

    [Fact]
    public void Load_RejectsGarbage()
    {
        var exception = Assert.Throws<PdfiumException>(() => PdfiumDocument.Load("esto no es un pdf"u8.ToArray()));

        Assert.NotEqual(PdfiumError.Success, exception.Error);
    }

    [Fact]
    public void Render_PaintsContentInCorrectColour()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.SolidPage());
        using var page = document.LoadPage(0);

        var pixels = Rasterize(page, 200, 100);

        // Centro del rectángulo azul: BGRA = (255, 0, 0, 255).
        AssertPixel(pixels, 200, x: 100, y: 50, b: 255, g: 0, r: 0);

        // Esquina superior izquierda: papel blanco.
        AssertPixel(pixels, 200, x: 5, y: 5, b: 255, g: 255, r: 255);
    }

    [Fact]
    public void Render_KeepsUprightOrientation()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.TopBand());
        using var page = document.LoadPage(0);

        var pixels = Rasterize(page, 100, 100);

        // La banda está en la mitad superior del PDF: debe quedar arriba en la imagen.
        AssertPixel(pixels, 100, x: 50, y: 25, b: 255, g: 0, r: 0);
        AssertPixel(pixels, 100, x: 50, y: 75, b: 255, g: 255, r: 255);
    }

    [Fact]
    public void Render_OffsetRendersOnlyRequestedTile()
    {
        using var document = PdfiumDocument.Load(MinimalPdfFactory.SolidPage());
        using var page = document.LoadPage(0);

        // Tesela que cubre de (100,50) a (200,100) de la página completa (200x100).
        var pixels = Rasterize(page, 100, 50, tileX: 100, tileY: 50, pageDeviceWidth: 200, pageDeviceHeight: 100);

        AssertPixel(pixels, 100, x: 10, y: 10, b: 255, g: 0, r: 0);
        AssertPixel(pixels, 100, x: 95, y: 45, b: 255, g: 255, r: 255);
    }

    [Fact]
    public void Pages_CanBeReadFromSeparateThreads()
    {
        var pdf = MinimalPdfFactory.MultiPage(8);
        var results = new bool[4];

        Parallel.For(0, results.Length, i =>
        {
            using var document = PdfiumDocument.Load(pdf);
            using var page = document.LoadPage(i);
            _ = Rasterize(page, 40, 20);
            results[i] = document.PageCount == 8 && page.Index == i;
        });

        Assert.All(results, value => Assert.True(value));
    }

    private static byte[] Rasterize(
        PdfiumPage page,
        int width,
        int height,
        int tileX = 0,
        int tileY = 0,
        int pageDeviceWidth = -1,
        int pageDeviceHeight = -1)
    {
        var stride = width * 4;
        var pixels = new byte[stride * height];
        fixed (byte* pointer = pixels)
        {
            page.RenderTile(
                pointer,
                width,
                height,
                stride,
                pageDeviceWidth > 0 ? pageDeviceWidth : width,
                pageDeviceHeight > 0 ? pageDeviceHeight : height,
                tileX,
                tileY);
        }

        return pixels;
    }

    private static void AssertPixel(byte[] pixels, int stride, int x, int y, byte b, byte g, byte r)
    {
        var offset = (y * stride * 4) + (x * 4);
        Assert.Equal(b, pixels[offset]);
        Assert.Equal(g, pixels[offset + 1]);
        Assert.Equal(r, pixels[offset + 2]);
        Assert.Equal(255, pixels[offset + 3]);
    }
}
