using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Cambiar el tamaño de un objeto, mandarlo al frente o al fondo y borrar una zona entera.
/// Son las operaciones que el usuario espera de un editor de verdad.
/// </summary>
[Collection("PDFium")]
public sealed class ObjectArrangementTests
{
    /// <summary>Dos rectángulos: uno rojo a la izquierda y uno azul a la derecha.</summary>
    private static byte[] DosRectangulos()
        => MinimalPdfFactory.Page(
            "1 0 0 rg 10 10 40 40 re f\n0 0 1 rg 120 10 40 40 re f\n",
            200,
            100);

    [Fact]
    public void AnObjectGrowsAroundItsOwnCenter()
    {
        using var documento = PdfiumDocument.Load(DosRectangulos());
        using var pagina = documento.LoadPage(0);

        Assert.True(PdfPageContent.ScaleObject(pagina, 0, 2, 2));

        var caja = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(caja);

        // El cuadrado iba de 10 a 50 y su centro es 30: al doblarlo va de -10 a 70.
        Assert.InRange(caja.Value.Left, -11, -9);
        Assert.InRange(caja.Value.Right, 69, 71);
        Assert.InRange(caja.Value.Bottom, -11, -9);
        Assert.InRange(caja.Value.Top, 69, 71);
    }

    [Fact]
    public void AnObjectCanBeSentToTheFrontAndToTheBack()
    {
        using var documento = PdfiumDocument.Load(DosRectangulos());
        using var pagina = documento.LoadPage(0);

        Assert.True(PdfPageContent.CountObjects(pagina) >= 2);

        // Al frente: el primero pasa a ser el último de la lista.
        Assert.True(PdfPageContent.ReorderObject(pagina, 0, alFrente: true));
        var ultimo = PdfPageContent.GetObjectBounds(pagina, PdfPageContent.CountObjects(pagina) - 1);
        Assert.NotNull(ultimo);
        Assert.InRange(ultimo.Value.Left, 9, 11);

        // Al fondo: vuelve a ser el primero.
        Assert.True(PdfPageContent.ReorderObject(pagina, PdfPageContent.CountObjects(pagina) - 1, alFrente: false));
        var primero = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(primero);
        Assert.InRange(primero.Value.Left, 9, 11);
    }

    [Fact]
    public void TheZoneErasesWhatIsInsideAndNothingElse()
    {
        var pdf = DosRectangulos();

        // Coordenadas de pantalla (cero arriba) que cubren solo el rectangulo de la izquierda.
        var (limpio, quitados) = PdfStamping.RemoveArea(pdf, 0, 0, 45, 60, 95);

        Assert.Equal(1, quitados);

        using var resultado = PdfiumDocument.Load(limpio);
        using var pagina = resultado.LoadPage(0);

        var restante = Assert.Single(PdfPageContent.FindObjectsInArea(pagina, 0, 0, 200, 100));
        var caja = PdfPageContent.GetObjectBounds(pagina, restante);
        Assert.NotNull(caja);
        Assert.InRange(caja.Value.Left, 119, 121);
    }

    [Fact]
    public void EveryObjectInsideTheZoneIsFound()
    {
        using var documento = PdfiumDocument.Load(DosRectangulos());
        using var pagina = documento.LoadPage(0);

        Assert.Single(PdfPageContent.FindObjectsInArea(pagina, 0, 0, 80, 100));
        Assert.Equal(2, PdfPageContent.FindObjectsInArea(pagina, 0, 0, 200, 100).Count);
    }
}
