using System.Globalization;
using System.Text;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>El panel de propiedades lee los metadatos del documento.</summary>
[Collection("PDFium")]
public sealed class DocumentPropertiesTests
{
    [Fact]
    public void ReadsTitleAndAuthorFromTheInfoDictionary()
    {
        var pdf = PdfWithInfo("Manual de prueba", "Carlos Perez");

        using var documento = PdfiumDocument.Load(pdf);
        var meta = documento.GetMetadata();

        Assert.Equal("Manual de prueba", meta["Title"]);
        Assert.Equal("Carlos Perez", meta["Author"]);
        Assert.Equal(string.Empty, meta["Keywords"]);
    }

    [Fact]
    public void ADocumentWithoutMetadataReturnsEmptyValues()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage());
        var meta = documento.GetMetadata();

        // Todas las claves existen aunque el PDF no traiga /Info.
        Assert.Equal(8, meta.Count);
        Assert.All(meta.Values, value => Assert.Equal(string.Empty, value));
    }

    /// <summary>Construye un PDF de una página con título y autor.</summary>
    private static byte[] PdfWithInfo(string title, string author)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>",
            "<< /Length 0 >>\nstream\nendstream",
            string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Title ({title}) /Author ({author}) >>"),
        };

        using var stream = new MemoryStream();
        var writer = new StreamWriter(stream, Encoding.ASCII, 1024, leaveOpen: true) { NewLine = "\n" };

        writer.Write("%PDF-1.7\n");
        writer.Flush();

        var offsets = new List<long>();
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(stream.Position);
            writer.Write($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
            writer.Flush();
        }

        var xref = stream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write($"{offset:D10} 00000 n \n");
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R /Info 5 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        writer.Flush();

        return stream.ToArray();
    }
}
