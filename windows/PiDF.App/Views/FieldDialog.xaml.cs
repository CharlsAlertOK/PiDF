using System.Globalization;
using System.Windows;
using PiDF.PdfWrite;

namespace PiDF.App.Views;

/// <summary>Pide el nombre y el tipo del campo que se va a crear en la zona marcada.</summary>
public partial class FieldDialog : Window
{
    public FieldDialog(double width, double height, string suggestedName)
    {
        InitializeComponent();

        NameInput.Text = suggestedName;
        SizeText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Zona marcada: {width:0} × {height:0} pt. El campo se creará con ese tamaño.");

        Loaded += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };

        KindInput.SelectionChanged += (_, _) => UpdateKind();
        UpdateKind();
    }

    /// <summary>Nombre del campo, sin espacios.</summary>
    public string FieldName => NameInput.Text.Trim();

    /// <summary>Tipo elegido.</summary>
    public PdfFieldKind Kind =>
        (KindInput.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() == "check"
            ? PdfFieldKind.CheckBox
            : PdfFieldKind.Text;

    /// <summary>Valor inicial, o <c>null</c> si se deja vacío.</summary>
    public string? Value =>
        ValueInput.Text.Trim().Length > 0 ? ValueInput.Text.Trim() : null;

    private void UpdateKind()
    {
        // En una casilla el valor es «marcada» o «sin marcar», no un texto libre.
        ValuePanel.Visibility = Kind == PdfFieldKind.Text ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (FieldName.Length == 0)
        {
            NameInput.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
