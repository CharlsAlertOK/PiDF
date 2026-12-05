using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PiDF.App.Views;

/// <summary>Pide el texto, el tamaño y el color que se van a escribir sobre la página.</summary>
public partial class TextEditDialog : Window
{
    public TextEditDialog()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            ContentInput.Focus();
            UpdateSize();
        };
    }

    /// <summary>Texto escrito, con los saltos de línea tal y como se ve.</summary>
    public string TypedText => ContentInput.Text.Replace("\r\n", "\n", StringComparison.Ordinal);

    public double TextSize => Math.Round(SizeInput.Value, 1);

    public byte Red => ColorValue(0);

    public byte Green => ColorValue(1);

    public byte Blue => ColorValue(2);

    private byte ColorValue(int index)
    {
        if (ColorInput.SelectedItem is not System.Windows.Controls.ComboBoxItem item ||
            item.Tag is not string tag)
        {
            return 0;
        }

        var parts = tag.Split(',');
        return parts.Length > index && byte.TryParse(parts[index], CultureInfo.InvariantCulture, out var value)
            ? value
            : (byte)0;
    }

    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateSize();

    private void UpdateSize()
    {
        if (SizeText is null)
        {
            return;
        }

        SizeText.Text = $"{Math.Round(SizeInput.Value, 0):0} puntos";
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ContentInput.Text))
        {
            WarningText.Text = "Escribe algo antes de continuar.";
            ContentInput.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
