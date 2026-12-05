using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>Insertar las páginas de otro PDF en medio de un documento.</summary>
[Collection("PDFium")]
public sealed class InsertPagesTests
{
    private static byte[] Destino => MinimalPdfFactory.TextPages("cero", "final");
    private static byte[] Origen => MinimalPdfFactory.TextPages("dos", "tres");

    [Fact]
    public void Insert_PoneLasPaginasEnElHuecoIndicado()
    {
        var resultado = PdfPageOperations.Insert(Destino, Origen, 1);

        using var documento = PdfiumDocument.Load(resultado);

        Assert.Equal(4, documento.PageCount);
        Assert.StartsWith("cero", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
        Assert.StartsWith("dos", documento.GetTextLayout(1).Text, StringComparison.Ordinal);
        Assert.StartsWith("tres", documento.GetTextLayout(2).Text, StringComparison.Ordinal);
        Assert.StartsWith("final", documento.GetTextLayout(3).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Insert_AlFinalAnadeLasPaginas()
    {
        var resultado = PdfPageOperations.Insert(Destino, Origen, 99);

        using var documento = PdfiumDocument.Load(resultado);

        Assert.Equal(4, documento.PageCount);
        Assert.StartsWith("final", documento.GetTextLayout(1).Text, StringComparison.Ordinal);
        Assert.StartsWith("dos", documento.GetTextLayout(2).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Insert_AlPrincipioDesplazaElResto()
    {
        var resultado = PdfPageOperations.Insert(Destino, Origen, 0);

        using var documento = PdfiumDocument.Load(resultado);

        Assert.StartsWith("dos", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
        Assert.StartsWith("cero", documento.GetTextLayout(2).Text, StringComparison.Ordinal);
    }
}
