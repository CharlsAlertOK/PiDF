namespace PiDF.Pdfium;

/// <summary>Tipos de campo de formulario que entiende PDFium.</summary>
public enum PdfFormFieldKind
{
    Unknown = 0,
    PushButton = 1,
    CheckBox = 2,
    RadioButton = 3,
    ComboBox = 4,
    ListBox = 5,
    TextField = 6,
    Signature = 7,
}

/// <summary>
/// Un campo de formulario (AcroForm) de una página, con su nombre y su valor actual.
/// El nombre es el que usa el PDF para identificar el campo y puede repetirse entre
/// páginas cuando todas comparten el mismo campo.
/// </summary>
public sealed record PdfFormField(int PageIndex, string Name, PdfFormFieldKind Kind, string Value)
{
    /// <summary>Nombre legible del tipo, para enseñarlo en la interfaz.</summary>
    public string KindName => Kind switch
    {
        PdfFormFieldKind.TextField => "Texto",
        PdfFormFieldKind.CheckBox => "Casilla",
        PdfFormFieldKind.RadioButton => "Opción",
        PdfFormFieldKind.ComboBox => "Lista desplegable",
        PdfFormFieldKind.ListBox => "Lista",
        PdfFormFieldKind.PushButton => "Botón",
        PdfFormFieldKind.Signature => "Firma",
        _ => "Campo",
    };

    /// <summary>Si el valor se puede escribir desde la aplicación.</summary>
    public bool CanEdit => Kind is PdfFormFieldKind.TextField
        or PdfFormFieldKind.ComboBox
        or PdfFormFieldKind.ListBox
        or PdfFormFieldKind.CheckBox;
}
