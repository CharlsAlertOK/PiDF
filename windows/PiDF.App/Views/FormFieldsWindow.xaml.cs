using System.Globalization;
using System.Windows;
using PiDF.Pdfium;

namespace PiDF.App.Views;

/// <summary>Ventana para rellenar los campos de un formulario AcroForm.</summary>
public partial class FormFieldsWindow : Window
{
    public FormFieldsWindow(IReadOnlyList<PdfFormField> fields)
    {
        InitializeComponent();

        Fields = BuildRows(fields);
        DataContext = this;
    }

    public IReadOnlyList<FormFieldRow> Fields { get; }

    /// <summary>Solo los campos que el usuario ha cambiado, con su nombre real en el PDF.</summary>
    public IReadOnlyDictionary<string, string> ChangedValues => Fields
        .Where(row => row.CanEdit && !string.Equals(row.Value, row.Original, StringComparison.Ordinal))
        .GroupBy(row => row.Name, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => group.Last().Value, StringComparer.Ordinal);

    private static List<FormFieldRow> BuildRows(IReadOnlyList<PdfFormField> fields)
    {
        var rows = new List<FormFieldRow>(fields.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var field in fields)
        {
            // Un mismo campo puede aparecer en varias páginas: se enseña una sola vez.
            if (!seen.Add(field.Name))
            {
                continue;
            }

            rows.Add(new FormFieldRow
            {
                Name = field.Name,
                KindName = field.KindName,
                PageLabel = (field.PageIndex + 1).ToString(CultureInfo.InvariantCulture),
                CanEdit = field.CanEdit,
                Value = field.Value,
                Original = field.Value,
                Hint = field.Kind switch
                {
                    PdfFormFieldKind.CheckBox => "sí para marcarla, no para dejarla vacía",
                    PdfFormFieldKind.Signature => "Este campo se firma con un certificado, no aquí.",
                    PdfFormFieldKind.PushButton => "Los botones no guardan texto.",
                    _ => "Valor del campo",
                },
            });
        }

        return rows;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (ChangedValues.Count == 0)
        {
            DialogResult = false;
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

/// <summary>Fila editable de la lista de campos.</summary>
public sealed class FormFieldRow
{
    public required string Name { get; init; }

    public required string KindName { get; init; }

    public required string PageLabel { get; init; }

    public required string Hint { get; init; }

    public required string Original { get; init; }

    public bool CanEdit { get; init; }

    public string Value { get; set; } = string.Empty;
}
