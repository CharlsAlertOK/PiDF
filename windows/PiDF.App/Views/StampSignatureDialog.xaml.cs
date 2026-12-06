using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace PiDF.App.Views;

/// <summary>Raya que acompaña a la firma estampada.</summary>
public enum SignatureLine
{
    /// <summary>Sin raya.</summary>
    None,

    /// <summary>Raya por encima del texto.</summary>
    Above,

    /// <summary>Raya por debajo del texto.</summary>
    Below,
}

/// <summary>Lo que el usuario ha elegido para su firma estampada.</summary>
public sealed record SignatureStamp(string Text, SignatureLine Line, double FontSize);

/// <summary>
/// Pregunta qué debe decir la firma antes de ponerla: nombre, si lleva «Firmado por», la
/// fecha y la raya. Después el usuario hace clic donde la quiere.
/// </summary>
public partial class StampSignatureDialog : Window
{
    public StampSignatureDialog()
    {
        InitializeComponent();

        NameBox.Text = Environment.UserName;
        DateBoxText.Text = DateTime.Now.ToString("d", CultureInfo.CurrentCulture);

        NameBox.TextChanged += (_, _) => ActualizarVistaPrevia();
        DateBoxText.TextChanged += (_, _) => ActualizarVistaPrevia();
        PrefixBox.Click += (_, _) => ActualizarVistaPrevia();
        DateBox.Click += (_, _) => ActualizarVistaPrevia();
        LineBox.SelectionChanged += (_, _) => ActualizarVistaPrevia();

        ActualizarVistaPrevia();
    }

    /// <summary>Firma configurada, lista para escribir en la página.</summary>
    public SignatureStamp Sello { get; private set; } = new(string.Empty, SignatureLine.None, 11);

    private void ActualizarVistaPrevia()
    {
        PreviewText.Text = ComponerTexto();
        DateBoxText.IsEnabled = DateBox.IsChecked == true;
    }

    private string ComponerTexto()
    {
        var nombre = NameBox.Text.Trim();
        var partes = new List<string>();

        if (PrefixBox.IsChecked == true)
        {
            partes.Add(nombre.Length > 0 ? $"Firmado por {nombre}" : "Firmado");
        }
        else if (nombre.Length > 0)
        {
            partes.Add(nombre);
        }

        if (DateBox.IsChecked == true && DateBoxText.Text.Trim() is { Length: > 0 } fecha)
        {
            partes.Add(fecha);
        }

        return string.Join(" · ", partes);
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        var texto = ComponerTexto();

        if (texto.Length == 0)
        {
            MessageBox.Show(
                this,
                "Escribe un nombre o marca que quieres que aparezca la fecha.",
                "Firma sin contenido",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        Sello = new SignatureStamp(texto, LineaElegida(), 11);
        DialogResult = true;
    }

    private SignatureLine LineaElegida()
        => LineBox.SelectedItem is ComboBoxItem { Tag: string etiqueta } && Enum.TryParse<SignatureLine>(etiqueta, out var linea)
            ? linea
            : SignatureLine.None;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
