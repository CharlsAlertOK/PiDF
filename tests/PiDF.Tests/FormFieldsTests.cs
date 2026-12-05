using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Rellenar un formulario tiene que dejar el valor dentro del PDF: si al volver a leerlo
/// sigue el valor viejo, la función no sirve para nada.
/// </summary>
[Collection("PDFium")]
public sealed class FormFieldsTests
{
    private static byte[] Document => MinimalPdfFactory.FormDocument();

    [Fact]
    public void GetFormFields_EncuentraElTextoYLaCasilla()
    {
        var fields = PdfPageOperations.GetFormFields(Document);

        Assert.Equal(2, fields.Count);

        var texto = Assert.Single(fields, field => field.Name == "nombre");
        Assert.Equal(PdfFormFieldKind.TextField, texto.Kind);
        Assert.Equal("sin valor", texto.Value);
        Assert.Equal(0, texto.PageIndex);

        var casilla = Assert.Single(fields, field => field.Name == "acepto");
        Assert.Equal(PdfFormFieldKind.CheckBox, casilla.Kind);
        Assert.True(casilla.CanEdit);
    }

    [Fact]
    public void FillForm_GuardaElValorEscrito()
    {
        var filled = PdfPageOperations.FillForm(
            Document,
            new Dictionary<string, string> { ["nombre"] = "Carlos" },
            out var updated);

        Assert.Equal(1, updated);

        var fields = PdfPageOperations.GetFormFields(filled);
        Assert.Equal("Carlos", Assert.Single(fields, field => field.Name == "nombre").Value);
    }

    [Fact]
    public void FillForm_MarcaLaCasillaConUnSi()
    {
        var filled = PdfPageOperations.FillForm(
            Document,
            new Dictionary<string, string> { ["acepto"] = "sí" },
            out var updated);

        Assert.Equal(1, updated);

        var casilla = Assert.Single(PdfPageOperations.GetFormFields(filled), field => field.Name == "acepto");
        Assert.Equal("Yes", casilla.Value);
    }

    [Fact]
    public void FillForm_RechazaUnaListaVacia()
    {
        Assert.Throws<ArgumentException>(() =>
            PdfPageOperations.FillForm(Document, new Dictionary<string, string>(), out _));
    }

    [Fact]
    public void SetFormFieldValue_NoTocaCamposQueNoExisten()
    {
        using var document = PdfiumDocument.Load(Document);
        using var page = document.LoadPage(0);

        Assert.Equal(0, page.SetFormFieldValue("no-existe", "x"));
    }
}
