using PiDF.Pdf;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>Comparar dos versiones por el texto de cada página.</summary>
[Collection("PDFium")]
public sealed class PdfComparerTests
{
    [Fact]
    public void Compare_SenalaLasLineasQueCambian()
    {
        var antes = MinimalPdfFactory.TextDocument("Presupuesto", "Total: 100 USD");
        var despues = MinimalPdfFactory.TextDocument("Presupuesto", "Total: 120 USD");

        var diferencias = PdfComparer.Compare(antes, despues);

        var pagina = Assert.Single(diferencias);
        Assert.Equal(1, pagina.PageNumber);
        Assert.Contains("Total: 100 USD", pagina.Removed);
        Assert.Contains("Total: 120 USD", pagina.Added);
        Assert.DoesNotContain("Presupuesto", pagina.Removed);
    }

    [Fact]
    public void Compare_NoDevuelveNadaSiSonIguales()
    {
        var documento = MinimalPdfFactory.TextDocument("igual", "esto no cambia");

        Assert.Empty(PdfComparer.Compare(documento, documento));
    }

    [Fact]
    public void Compare_DetectaPaginasDeMas()
    {
        var corto = MinimalPdfFactory.TextPages("uno");
        var largo = MinimalPdfFactory.TextPages("uno", "dos");

        var diferencias = PdfComparer.Compare(corto, largo);

        var pagina = Assert.Single(diferencias);
        Assert.Equal(2, pagina.PageNumber);
        Assert.Contains("dos", pagina.Added);
        Assert.Empty(pagina.Removed);
    }
}
