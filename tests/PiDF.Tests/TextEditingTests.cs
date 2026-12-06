using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Editar un texto tiene que cambiar el texto original en su sitio, conservando la fuente y
/// sin dejar una copia al lado ni un parche encima.
/// </summary>
[Collection("PDFium")]
public sealed class TextEditingTests
{
    [Fact]
    public void ReplacingTextInTheObjectChangesItInPlace()
    {
        var original = MinimalPdfFactory.TextPages("Linea uno del documento");

        byte[] resultado;

        using (var documento = PdfiumDocument.Load(original))
        {
            using var pagina = documento.LoadPage(0);
            var indice = BuscarObjetoConTexto(pagina, "Linea uno");

            Assert.True(indice >= 0, "No se encontró el objeto de texto de la primera línea.");
            Assert.True(
                PdfPageContent.ReplaceTextInObject(pagina, indice, "Linea uno del documento", "LINEA CAMBIADA"),
                "No se pudo reemplazar el texto dentro del objeto.");

            resultado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(resultado);
        var texto = releido.GetTextLayout(0).Text;

        Assert.Contains("LINEA CAMBIADA", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Linea uno", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void ReplacingTextKeepsAPrintableFontSize()
    {
        var original = MinimalPdfFactory.TextPages("Texto original con formato");

        byte[] resultado;

        using (var documento = PdfiumDocument.Load(original))
        {
            using var pagina = documento.LoadPage(0);
            var indice = BuscarObjetoConTexto(pagina, "original");

            Assert.True(indice >= 0);
            Assert.True(PdfPageContent.ReplaceTextInObject(pagina, indice, "original", "cambiado"));
            resultado = documento.SaveBytes();
        }

        using var releido = PdfiumDocument.Load(resultado);
        var layout = releido.GetTextLayout(0);

        Assert.Contains("cambiado", layout.Text, StringComparison.Ordinal);

        var posicion = layout.Text.IndexOf("cambiado", StringComparison.Ordinal);
        Assert.True(layout.FontSizeAt(posicion) > 2, "El texto nuevo se quedó sin tamaño de letra.");
    }

    private static int BuscarObjetoConTexto(PdfiumPage pagina, string buscado)
    {
        for (var i = 0; i < PdfPageContent.CountObjects(pagina); i++)
        {
            if (PdfPageContent.GetTextOfObject(pagina, i)?.Contains(buscado, StringComparison.Ordinal) == true)
            {
                return i;
            }
        }

        return -1;
    }
}
