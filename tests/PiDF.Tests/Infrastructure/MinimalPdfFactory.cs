using System.Globalization;
using System.Text;

namespace PiDF.Tests.Infrastructure;

/// <summary>
/// Genera PDF mínimos válidos en memoria para las pruebas.
/// Se construyen a mano (con tabla xref correcta) para no depender de ninguna librería externa.
/// </summary>
internal static class MinimalPdfFactory
{
    /// <summary>Construye una página con el flujo de contenido indicado.</summary>
    public static byte[] Page(string content, int widthPt, int heightPt, int rotate = 0)
    {
        var rotateEntry = rotate == 0 ? string.Empty : $" /Rotate {rotate}";

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {widthPt} {heightPt}] /Contents 4 0 R /Resources << >>{rotateEntry} >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
        };

        return Assemble(objects);
    }

    /// <summary>
    /// Hoja con una etiqueta de 4×6 pulgadas (288×432 pt) colocada en la esquina
    /// superior izquierda indicada, más contenido interno para que se vea real.
    /// </summary>
    public static byte[] SheetWithLabel(
        double labelLeft = 100,
        double labelTop = 120,
        double labelWidth = 288,
        double labelHeight = 432,
        int pageWidth = 612,
        int pageHeight = 792)
    {
        var builder = new LabelContentBuilder();

        // Las coordenadas del contenido están en espacio PDF (origen abajo a la izquierda).
        var bottom = pageHeight - labelTop - labelHeight;
        builder.Label(labelLeft, bottom, labelWidth, labelHeight);

        return Page(builder.ToString(), pageWidth, pageHeight);
    }

    /// <summary>Hoja con dos etiquetas 4×6 una al lado de la otra.</summary>
    public static byte[] SheetWithTwoLabels(int pageWidth = 700, int pageHeight = 460)
    {
        var builder = new LabelContentBuilder();
        builder.Label(30, 20, 288, 432);
        builder.Label(370, 20, 288, 432);
        return Page(builder.ToString(), pageWidth, pageHeight);
    }

    /// <summary>Página que ya mide exactamente 4×6 pulgadas.</summary>
    public static byte[] ExactLabelPage()
    {
        var builder = new LabelContentBuilder();
        builder.Label(0, 0, 288, 432);
        return Page(builder.ToString(), 288, 432);
    }

    /// <summary>Página con una etiqueta pero con la página girada 90°.</summary>
    public static byte[] RotatedSheetWithLabel()
    {
        // Página vertical 612x792 girada: se muestra como 792x612.
        var builder = new LabelContentBuilder();
        builder.Label(100, 200, 288, 432);
        return Page(builder.ToString(), 612, 792, rotate: 90);
    }

    /// <summary>Página con texto normal (muchas líneas de ancho completo): no es una etiqueta.</summary>
    public static byte[] TextPage(int pageWidth = 612, int pageHeight = 792)
    {
        var builder = new LabelContentBuilder();
        for (var line = 0; line < 40; line++)
        {
            builder.Bar(72, pageHeight - 90 - (line * 16), pageWidth - 144, 7);
        }

        return Page(builder.ToString(), pageWidth, pageHeight);
    }

    /// <summary>Página en blanco.</summary>
    public static byte[] BlankPage(int pageWidth = 612, int pageHeight = 792)
        => Page(string.Empty, pageWidth, pageHeight);

    /// <summary>Ayuda a componer flujos de contenido con rectángulos.</summary>
    internal sealed class LabelContentBuilder
    {
        private readonly StringBuilder _builder = new();

        /// <summary>Dibuja una etiqueta: borde claro y varias barras oscuras dentro.</summary>
        public LabelContentBuilder Label(double left, double bottom, double width, double height)
        {
            // Borde tenue de la etiqueta.
            Rect(left, bottom, width, height, 0.85, 0.85, 0.85);

            // Contenido: cabecera, barras de texto y un bloque de código de barras.
            Bar(left + (width * 0.08), bottom + (height * 0.86), width * 0.84, height * 0.06);
            Bar(left + (width * 0.08), bottom + (height * 0.76), width * 0.55, height * 0.03);
            Bar(left + (width * 0.08), bottom + (height * 0.70), width * 0.70, height * 0.02);
            Bar(left + (width * 0.08), bottom + (height * 0.05), width * 0.30, height * 0.14);

            return this;
        }

        public LabelContentBuilder Bar(double left, double bottom, double width, double height)
        {
            Rect(left, bottom, width, height, 0, 0, 0);
            return this;
        }

        public LabelContentBuilder Rect(
            double left,
            double bottom,
            double width,
            double height,
            double r,
            double g,
            double b)
        {
            _builder.Append(CultureInfo.InvariantCulture, $"{r:0.###} {g:0.###} {b:0.###} rg\n");
            _builder.Append(
                CultureInfo.InvariantCulture,
                $"{left:0.###} {bottom:0.###} {width:0.###} {height:0.###} re f\n");
            return this;
        }

        public override string ToString() => _builder.ToString();
    }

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
