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

    /// <summary>
    /// Reproduce una hoja carta con una etiqueta apaisada pegada a la esquina superior
    /// izquierda y marcas de agua grises alrededor: el caso real de las etiquetas de
    /// devolución guardadas con un editor que estampa su propia marca.
    /// </summary>
    public static byte[] SheetWithLandscapeLabelAndWatermark()
    {
        const double left = 125;
        const double bottom = 453.6;
        const double width = 379;
        const double height = 272.9;

        var builder = new LabelContentBuilder();

        // Marco negro de la etiqueta.
        builder.Rect(left, bottom, width, 1.5, 0, 0, 0);
        builder.Rect(left, bottom + height - 1.5, width, 1.5, 0, 0, 0);
        builder.Rect(left, bottom, 1.5, height, 0, 0, 0);
        builder.Rect(left + width - 1.5, bottom, 1.5, height, 0, 0, 0);

        // Franja sólida junto al borde izquierdo: al girar la etiqueta debe quedar abajo.
        builder.Rect(left + 6, bottom + 6, 10, height - 12, 0, 0, 0);

        // Código de barras y líneas de texto dentro de la etiqueta.
        for (var index = 0; index < 24; index++)
        {
            builder.Rect(left + 30 + (index * 9), bottom + 40, 3.5, 120, 0, 0, 0);
        }

        for (var index = 0; index < 6; index++)
        {
            builder.Rect(left + 250, bottom + 40 + (index * 18), 100, 6, 0, 0, 0);
        }

        // Marca de agua gris: toca el marco y cruza la hoja. No debe unir la etiqueta
        // con el resto de la página ni alterar su proporción.
        builder.Rect(left - 40, bottom - 12, 420, 10, 0.72, 0.72, 0.72);
        builder.Rect(left + 60, 150, 300, 26, 0.72, 0.72, 0.72);

        // Logotipo de color del editor, arriba a la derecha.
        builder.Rect(430, 745, 120, 28, 0.35, 0.55, 0.85);

        return Page(builder.ToString(), 612, 792);
    }

    /// <summary>
    /// Página carta con texto real usando la fuente Helvetica estándar (sin incrustar).
    /// Sirve para probar la extracción de texto y la búsqueda.
    /// </summary>
    public static byte[] TextDocument(params string[] lines)
    {
        var content = new StringBuilder();
        content.Append("BT /F1 14 Tf 72 700 Td 18 TL\n");

        foreach (var line in lines)
        {
            content.Append('(').Append(Escape(line)).Append(") Tj T*\n");
        }

        content.Append("ET\n");
        var stream = content.ToString();

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {stream.Length} >>\nstream\n{stream}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        return Assemble(objects);
    }

    /// <summary>
    /// Un documento con una página por texto, cada una con su propia frase. Sirve para
    /// comprobar el orden de las páginas después de insertar, unir o dividir.
    /// </summary>
    public static byte[] TextPages(params string[] texts)
    {
        if (texts.Length == 0)
        {
            throw new ArgumentException("Hace falta al menos un texto.", nameof(texts));
        }

        // 1 catálogo, 2 árbol de páginas y, por cada página, la página, su flujo y la fuente
        // compartida se repite para no complicar los índices.
        var kids = new StringBuilder();
        for (var i = 0; i < texts.Length; i++)
        {
            kids.Append(3 + (i * 3)).Append(" 0 R ");
        }

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids.ToString().TrimEnd()}] /Count {texts.Length} >>",
        };

        for (var i = 0; i < texts.Length; i++)
        {
            var stream = $"BT /F1 14 Tf 72 700 Td ({Escape(texts[i])}) Tj ET";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents {4 + (i * 3)} 0 R /Resources << /Font << /F1 {5 + (i * 3)} 0 R >> >> >>");
            objects.Add($"<< /Length {stream.Length} >>\nstream\n{stream}endstream");
            objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        }

        return Assemble(objects);
    }

    /// <summary>
    /// PÃ¡gina con la caja de recorte desplazada: el texto se dibuja en coordenadas PDF
    /// normales, pero lo que se ve empieza mÃ¡s arriba. Es lo que pasa en muchos PDF hechos
    /// con programas de maquetaciÃ³n y lo que descoloca las marcas si se resta la altura.
    /// </summary>
    public static byte[] OffsetCropBoxPage(double cropBottom = 40, double cropTop = 752)
    {
        const string content = "BT /F1 14 Tf 72 700 Td (Hola mundo) Tj ET";

        var caja = string.Create(
            CultureInfo.InvariantCulture,
            $"[0 {cropBottom} 612 {cropTop}]");

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /CropBox {caja} /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        return Assemble(objects);
    }

    private static string Escape(string text)        => text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);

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

    /// <summary>
    /// Página de un documento de 7×9 in con cabecera sólida, una columna de texto y pie.
    /// La columna mide casi lo mismo que una etiqueta 4×6 (200×298 pt), así que se parece a
    /// una etiqueta por proporción y tamaño aunque la página sea texto normal. Reproduce el
    /// caso real que marcaba etiquetas inexistentes en documentos de texto.
    /// </summary>
    public static byte[] TextColumnsPage()
    {
        var builder = new LabelContentBuilder();

        builder.Bar(0, 595.4, 504, 52.6);

        for (var line = 0; line < 30; line++)
        {
            builder.Bar(54.7, 500 - (line * 10), 200, 8);
        }

        for (var line = 0; line < 6; line++)
        {
            builder.Bar(54.7, 150 - (line * 15), 400, 13);
        }

        return Page(builder.ToString(), 504, 648);
    }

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

        // Los objetos van numerados: 1 catálogo, 2 árbol de páginas y luego, por cada
        // página, el objeto de la página y el de su flujo de contenido.
        var kids = new StringBuilder();
        for (var i = 0; i < pageCount; i++)
        {
            kids.Append(3 + (i * 2)).Append(" 0 R ");
        }

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{kids.ToString().TrimEnd()}] /Count {pageCount} >>",
        };

        for (var i = 0; i < pageCount; i++)
        {
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents {4 + (i * 2)} 0 R /Resources << >> >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}endstream");
        }

        return Assemble(objects);
    }

    /// <summary>
    /// PDF de una página con dos campos de formulario: un campo de texto («nombre») y una
    /// casilla («acepto»), construidos como AcroForm de verdad.
    /// </summary>
    public static byte[] FormDocument()
    {
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 7 0 R >> >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [5 0 R 6 0 R] /Contents 4 0 R >>",
            "<< /Length 46 >>\nstream\nBT /Helv 14 Tf 72 740 Td (Formulario de prueba) Tj ET\nendstream",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (nombre) /V (sin valor) /Rect [72 700 300 730] /P 3 0 R /F 4 /DA (/Helv 12 Tf 0 g) >>",
            "<< /Type /Annot /Subtype /Widget /FT /Btn /T (acepto) /V /Off /Rect [72 650 90 668] /P 3 0 R /F 4 /AS /Off >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        return Assemble(bodies);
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
