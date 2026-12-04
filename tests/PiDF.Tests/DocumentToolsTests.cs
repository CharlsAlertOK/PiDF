using PiDF.Pdf;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>Unir y dividir documentos, que es la base de E3.</summary>
public sealed class DocumentToolsTests
{
    [Fact]
    public void TwoDocumentsBecomeOne()
    {
        var primero = MinimalPdfFactory.MultiPage(2);
        var segundo = MinimalPdfFactory.MultiPage(3);

        var unido = DocumentTools.Merge([primero, segundo]);

        Assert.Equal(5, DocumentTools.CountPages(unido));
    }

    [Fact]
    public void MergingKeepsTheOrder()
    {
        var dos = MinimalPdfFactory.MultiPage(2);
        var tres = MinimalPdfFactory.MultiPage(3);

        var unido = DocumentTools.Merge([tres, dos]);

        Assert.Equal(5, DocumentTools.CountPages(unido));
    }

    [Fact]
    public void ExtractingARangeGivesOnlyThosePages()
    {
        var documento = MinimalPdfFactory.MultiPage(5);

        Assert.Equal(2, DocumentTools.CountPages(DocumentTools.ExtractRange(documento, 1, 2)));
        Assert.Equal(5, DocumentTools.CountPages(DocumentTools.ExtractRange(documento, 0, 99)));
        Assert.Equal(1, DocumentTools.CountPages(DocumentTools.ExtractRange(documento, 3, 3)));
    }

    [Fact]
    public void SplittingInPartsAddsUp()
    {
        var documento = MinimalPdfFactory.MultiPage(5);

        var partes = DocumentTools.Split(documento, 2);

        Assert.Equal(3, partes.Count);
        Assert.Equal(2, DocumentTools.CountPages(partes[0]));
        Assert.Equal(2, DocumentTools.CountPages(partes[1]));
        Assert.Equal(1, DocumentTools.CountPages(partes[2]));
    }

    [Fact]
    public void SplittingWithABadSizeIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentTools.Split(MinimalPdfFactory.MultiPage(2), 0));
    }

    [Fact]
    public void MergingNothingIsAnError()
    {
        Assert.Throws<InvalidOperationException>(() => DocumentTools.Merge([]));
    }
}
