using System.Text;
using PiDF.Pdfium;

namespace PiDF.Tests;

public sealed class FdfRoundTripTests
{
    [Fact]
    public void WriteAndReadKeepTextValues()
    {
        PdfFormField[] campos =
        [
            new(0, "nombre", PdfFormFieldKind.TextField, "Ana"),
            new(0, "apellido", PdfFormFieldKind.TextField, "Pérez"),
            new(1, "importe", PdfFormFieldKind.TextField, "1.234,56 $"),
        ];

        var fdf = Fdf.Write(campos);
        var leidos = Fdf.Read(fdf);

        Assert.Equal(3, leidos.Count);
        Assert.Equal("Ana", leidos["nombre"]);
        Assert.Equal("Pérez", leidos["apellido"]);
        Assert.Equal("1.234,56 $", leidos["importe"]);
    }

    [Fact]
    public void CheckBoxIsWrittenAsAName()
    {
        PdfFormField[] campos = [new(0, "acepto", PdfFormFieldKind.CheckBox, "Yes")];

        var fdf = Fdf.Write(campos);
        var texto = Encoding.ASCII.GetString(fdf);

        Assert.Contains("/V /Yes", texto, StringComparison.Ordinal);
        Assert.Equal("Yes", Fdf.Read(fdf)["acepto"]);
    }

    [Fact]
    public void ReadUnderstandsAcrobatHexadecimalStrings()
    {
        const string texto = """
            %FDF-1.2
            1 0 obj
            << /FDF << /Fields [
            << /T (nombre) /V (Ana) >>
            << /T (apellido) /V <FEFF005000E900720065007A> >>
            ] >> >>
            endobj
            trailer
            << /Root 1 0 R >>
            %%EOF
            """;

        var valores = Fdf.Read(Encoding.ASCII.GetBytes(texto));

        Assert.Equal("Ana", valores["nombre"]);
        Assert.Equal("Pérez", valores["apellido"]);
    }

    [Fact]
    public void ReadUnderstandsEscapedParentheses()
    {
        const string texto = "%FDF-1.2\n1 0 obj\n<< /FDF << /Fields [ << /T (nota) /V (a \\(b\\) c) >> ] >> >>\n";

        var valores = Fdf.Read(Encoding.ASCII.GetBytes(texto));

        Assert.Equal("a (b) c", valores["nota"]);
    }

    [Fact]
    public void ReadReturnsEmptyWhenThereAreNoFields()
    {
        var valores = Fdf.Read(Encoding.ASCII.GetBytes("%FDF-1.2\n1 0 obj\n<< /FDF << >> >>\n"));

        Assert.Empty(valores);
    }
}
