using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Resaltar y subrayar se aplican al texto seleccionado, que ocupa varias líneas: hay que
/// pintar una marca por cada línea, en una sola pasada.
/// </summary>
[Collection("PDFium")]
public sealed class TextMarkTests
{
    private const int Ancho = 612;
    private const int Alto = 792;

    [Fact]
    public void ResaltarDosLineasPintaElDobleQueUna()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        var una = PixelesPintados(PdfStamping.MarkMany(
            pdf, 0, [(100, 100, 300, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0));

        var dos = PixelesPintados(PdfStamping.MarkMany(
            pdf,
            0,
            [(100, 100, 300, 116), (100, 130, 300, 146)],
            PdfStamping.PageMark.Highlight,
            255,
            212,
            0));

        Assert.True(una > 0, "la primera línea no se resaltó");
        Assert.True(dos > una * 1.8, $"dos líneas pintaron {dos} px y una sola {una} px");
    }

    [Fact]
    public void SubrayarDosLineasDejaDosLineasYNoUnBloque()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        var subrayado = PdfStamping.MarkMany(
            pdf,
            0,
            [(100, 100, 300, 116), (100, 130, 300, 146)],
            PdfStamping.PageMark.Underline,
            229,
            57,
            53,
            2);

        using var documento = PdfiumDocument.Load(subrayado);
        using var pagina = documento.LoadPage(0);

        // El subrayado no rellena: se queda en dos franjas finas, no en un bloque.
        Assert.True(ContarTinta(subrayado) < 300 * 46 / 2);
        Assert.True(PdfPageContent.CountObjects(pagina) >= 2);
    }

    [Fact]
    public void MarcarSinZonasNoTocaElDocumento()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);
        var resultado = PdfStamping.MarkMany(pdf, 0, [], PdfStamping.PageMark.Highlight, 255, 212, 0);

        Assert.Same(pdf, resultado);
    }

    private static int PixelesPintados(byte[] pdf)
        => ContarTinta(pdf);

    private static int ContarTinta(byte[] pdf)
    {
        using var documento = PdfiumDocument.Load(pdf);
        using var pagina = documento.LoadPage(0);

        var mapa = new byte[Ancho * Alto * 4];
        pagina.RenderPage(mapa, Ancho, Alto, Ancho * 4);

        var cuenta = 0;
        for (var y = 0; y < Alto; y++)
        {
            for (var x = 0; x < Ancho; x++)
            {
                var i = ((y * Ancho) + x) * 4;
                if ((mapa[i] + mapa[i + 1] + mapa[i + 2]) / 3 < 250)
                {
                    cuenta++;
                }
            }
        }

        return cuenta;
    }
}
