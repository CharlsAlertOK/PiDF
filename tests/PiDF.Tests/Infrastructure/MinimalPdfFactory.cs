using System.Globalization;
using System.Text;

namespace PiDF.Tests.Infrastructure;

/// <summary>
/// Genera PDF mínimos válidos en memoria para las pruebas.
/// Se construyen a mano (con tabla xref correcta) para no depender de ninguna librería externa.
/// </summary>
internal static class MinimalPdfFactory
{
    /// <summary>Una página con un rectángulo azul relleno de (20,20) a (180,80).</summary>
    public static byte[] SolidPage(int widthPt = 200, int heightPt = 100)
    {
        const string content = "0 0 1 rg 20 20 160 60 re f\n";

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {widthPt} {heightPt}] /Contents 4 0 R /Resources << >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
        };

        return Assemble(objects);
    }

    /// <summary>Página de 100x100 con una banda azul en la mitad superior (coordenadas PDF: y de 60 a 90).</summary>
    public static byte[] TopBand()
    {
        const string content = "0 0 1 rg 20 60 60 30 re f\n";

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
        };

        return Assemble(objects);
    }

    /// <summary>Un documento con <paramref name="pageCount"/> páginas de 200x100.</summary>
    public static byte[] MultiPage(int pageCount)    {
        const string content = "0 0 1 rg 20 20 160 60 re f\n";

        var kids = new StringBuilder();
        for (var i = 0; i < pageCount; i++)
        {
            kids.Append(pageCount + 1 + (i * 2)).Append(" 0 R ");
        }

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids.ToString().TrimEnd()}] /Count {pageCount} >>",
        };

        for (var i = 0; i < pageCount; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents {pageCount + 1 + (i * 2)} 0 R /Resources << >> >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}endstream");
        }

        return Assemble(objects);
    }

    private static byte[] Assemble(List<string> bodies)
    {
        var builder = new StringBuilder();
        builder.Append("%PDF-1.7\n");

        var offsets = new List<int>(bodies.Count);
        for (var i = 0; i < bodies.Count; i++)
        {
            offsets.Add(builder.Length);
            builder.Append(i + 1).Append(" 0 obj\n").Append(bodies[i]).Append("\nendobj\n");
        }

        var xrefOffset = builder.Length;
        builder.Append("xref\n0 ").Append(bodies.Count + 1).Append('\n');
        builder.Append("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            builder.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        builder.Append("trailer\n<< /Size ").Append(bodies.Count + 1).Append(" /Root 1 0 R >>\n");
        builder.Append("startxref\n").Append(xrefOffset).Append("\n%%EOF\n");

        return Encoding.ASCII.GetBytes(builder.ToString());
    }
}
