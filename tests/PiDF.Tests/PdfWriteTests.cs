using PiDF.Pdfium;
using PiDF.PdfWrite;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Lo que PDFium no sabe escribir y hace PDFsharp: imágenes dentro de una página y cifrado
/// AES-256. La prueba comprueba el resultado con PDFium, que es el que lo va a leer.
/// </summary>
[Collection("PDFium")]
public sealed class PdfWriteTests
{
    // JPEG rojo de 16×16, generado con el codificador de Windows.
    private static readonly byte[] RedJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIUFRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCAAQABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwD50ooor8MP9Uz/2Q==");

    [Fact]
    public void AnImageAddedWithPdfsharpIsVisibleToPdfium()
    {
        var original = MinimalPdfFactory.BlankPage();

        var result = PdfImageStamper.AddImage(original, 0, RedJpeg, 100, 100, 120, 120);

        using var documento = PdfiumDocument.Load(result);
        using var pagina = documento.LoadPage(0);

        Assert.Equal(1, PdfPageContent.CountObjects(pagina));
        Assert.Equal(PdfPageContent.TypeImage, PdfPageContent.GetObjectType(pagina, 0));

        var bounds = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(bounds);
        Assert.InRange(bounds.Value.Left, 99, 101);
        Assert.InRange(bounds.Value.Right, 219, 221);

        // Y se pinta de verdad: 120×120 píxeles rojos.
        const int width = 612;
        const int height = 792;
        var pixels = new byte[width * height * 4];
        pagina.RenderPage(pixels, width, height, width * 4);

        var red = 0;
        for (var index = 0; index < pixels.Length; index += 4)
        {
            if (pixels[index + 2] > 200 && pixels[index + 1] < 80 && pixels[index] < 80)
            {
                red++;
            }
        }

        Assert.InRange(red, 120 * 120 - 50, 120 * 120 + 50);
    }

    [Fact]
    public void TheOriginalContentSurvivesAddingAnImage()
    {
        var original = MinimalPdfFactory.TextDocument("Carlos Pérez");

        var result = PdfImageStamper.AddImage(original, 0, RedJpeg, 50, 50, 60, 60);

        using var documento = PdfiumDocument.Load(result);
        Assert.Contains("Carlos", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ProtectingAsksForThePasswordAndOpensWithIt()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato confidencial");

        var protectedPdf = PdfProtector.Protect(original, "abrir123", "dueno456");

        Assert.True(PdfProtector.IsProtected(protectedPdf));

        // Sin contraseña no se abre.
        Assert.Throws<PdfiumException>(() => PdfiumDocument.Load(protectedPdf));

        // Con la buena sí, y el contenido sigue ahí.
        using var abierto = PdfiumDocument.Load(protectedPdf, "abrir123");
        Assert.Contains("Contrato", abierto.GetTextLayout(0).Text, StringComparison.Ordinal);

        // Con una incorrecta, tampoco.
        Assert.Throws<PdfiumException>(() => PdfiumDocument.Load(protectedPdf, "otra"));
    }

    [Fact]
    public void TheEncryptionIsAes256()
    {
        var protectedPdf = PdfProtector.Protect(MinimalPdfFactory.BlankPage(), "clave", null);

        var text = System.Text.Encoding.Latin1.GetString(protectedPdf);

        Assert.Contains("/V 5", text, StringComparison.Ordinal);
        Assert.Contains("/R 6", text, StringComparison.Ordinal);
        Assert.Contains("AESV3", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RemovingTheProtectionLeavesAnOpenDocument()
    {
        var protectedPdf = PdfProtector.Protect(MinimalPdfFactory.TextDocument("Datos"), "clave", "dueno");

        var open = PdfProtector.RemoveProtection(protectedPdf, "dueno");

        Assert.False(PdfProtector.IsProtected(open));

        using var documento = PdfiumDocument.Load(open);
        Assert.Equal(1, documento.PageCount);
    }

    [Fact]
    public void ANewTextFieldIsReadAndCanBeFilled()
    {
        var original = MinimalPdfFactory.BlankPage();

        var result = PdfFormBuilder.AddFields(
            original,
            0,
            [new PdfFieldDefinition("cliente", PdfFieldKind.Text, 100, 600, 320, 630, "Carlos")]);

        using (var documento = PdfiumDocument.Load(result))
        {
            var field = Assert.Single(documento.LoadPage(0).GetFormFields());
            Assert.Equal("cliente", field.Name);
            Assert.Equal(PdfFormFieldKind.TextField, field.Kind);
            Assert.Equal("Carlos", field.Value);
        }

        // Y se puede rellenar con lo que ya tiene la aplicación.
        var filled = PdfPageOperations.FillForm(
            result,
            new Dictionary<string, string> { ["cliente"] = "Ana López" },
            out var updated);

        Assert.Equal(1, updated);
        Assert.Equal("Ana López", Assert.Single(PdfPageOperations.GetFormFields(filled)).Value);
    }

    [Fact]
    public void ANewCheckBoxIsReadAsACheckBox()
    {
        var result = PdfFormBuilder.AddFields(
            MinimalPdfFactory.BlankPage(),
            0,
            [new PdfFieldDefinition("acepto", PdfFieldKind.CheckBox, 100, 500, 118, 518, "true")]);

        using var documento = PdfiumDocument.Load(result);
        var field = Assert.Single(documento.LoadPage(0).GetFormFields());

        Assert.Equal("acepto", field.Name);
        Assert.Equal(PdfFormFieldKind.CheckBox, field.Kind);
    }

    [Fact]
    public void RewritingKeepsTheContentAndIsAValidPdf()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var limpio = PdfOptimizer.Rewrite(original, out var ahorro);

        using var documento = PdfiumDocument.Load(limpio);
        Assert.Equal(1, documento.PageCount);
        Assert.Contains("Contrato", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
        Assert.Equal(original.Length - limpio.Length, ahorro);
    }

    [Fact]
    public void CreatingFieldsKeepsTheOriginalContent()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var result = PdfFormBuilder.AddFields(
            original,
            0,
            [new PdfFieldDefinition("firma", PdfFieldKind.Text, 100, 200, 300, 230)]);

        using var documento = PdfiumDocument.Load(result);
        Assert.Contains("Contrato", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewLinkIsARealLinkAnnotation()
    {
        var result = PdfLinkBuilder.AddUriLink(
            MinimalPdfFactory.BlankPage(),
            0,
            left: 100,
            bottom: 600,
            right: 320,
            top: 624,
            "https://pidf.app/precios");

        using var documento = PdfiumDocument.Load(result);
        using var pagina = documento.LoadPage(0);

        // El subtipo 2 de PDFium es /Link.
        Assert.Contains(2, pagina.GetAnnotationSubtypes());

        // El diccionario no se comprime: la acción /URI tiene que estar legible.
        var texto = System.Text.Encoding.Latin1.GetString(result);
        Assert.Contains("/URI", texto, StringComparison.Ordinal);
        Assert.Contains("https://pidf.app/precios", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void LinksWithADangerousSchemeAreRejected()
    {
        Assert.Throws<ArgumentException>(() => PdfLinkBuilder.AddUriLink(
            MinimalPdfFactory.BlankPage(),
            0,
            100,
            600,
            320,
            624,
            "javascript:alert(1)"));
    }
}
