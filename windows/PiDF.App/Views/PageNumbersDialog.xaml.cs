using System.Globalization;
using System.Windows;
using PiDF.Pdfium;

namespace PiDF.App.Views;

/// <summary>Pide el formato, la posición y el tamaño de la numeración de páginas.</summary>
public partial class PageNumbersDialog : Window
{
    public PageNumbersDialog()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            FormatInput.Focus();
            FormatInput.SelectAll();
        };
    }

    /// <summary>Opciones listas para <see cref="PdfStamping.AddPageNumbers"/>.</summary>
    public PageNumberOptions Options => new()
    {
        Format = FormatInput.Text.Trim().Length == 0 ? "{n} / {total}" : FormatInput.Text.Trim(),
        FontSize = ParseDouble(SizeInput.Text, 10, 4, 72),
        StartAt = (int)ParseDouble(StartInput.Text, 1, 1, 99999),
        Position = SelectedPosition(),
    };

    private PageNumberPosition SelectedPosition()
    {
        var tag = (PositionInput.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString();
        return Enum.TryParse<PageNumberPosition>(tag, out var position) ? position : PageNumberPosition.BottomCenter;
    }

    private static double ParseDouble(string text, double fallback, double min, double max) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            ? Math.Clamp(value, min, max)
            : fallback;

    private void OnAccept(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
