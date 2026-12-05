using System.Globalization;
using System.Windows;
using PiDF.Pdfium;

namespace PiDF.App.Views;

/// <summary>Pide el texto, el tamaño, la opacidad y el ángulo de una marca de agua.</summary>
public partial class WatermarkDialog : Window
{
    private readonly int _currentPage;
    private readonly int _pageCount;

    public WatermarkDialog(int currentPage, int pageCount)
    {
        InitializeComponent();

        _currentPage = currentPage;
        _pageCount = pageCount;

        Loaded += (_, _) =>
        {
            WatermarkText.Focus();
            WatermarkText.SelectAll();
            UpdatePreview();
        };
    }

    /// <summary>Opciones listas para <see cref="PdfStamping.AddWatermark"/>.</summary>
    public WatermarkOptions Options => new()
    {
        Text = WatermarkText.Text.Trim(),
        FontSize = SizeInput.Value,
        Opacity = OpacityInput.Value / 100,
        RotationDegrees = SelectedAngle,
        Pages = SelectedPages(),
    };

    private double SelectedAngle =>
        double.TryParse((AngleInput.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var angle)
            ? angle
            : 45;

    private int[]? SelectedPages()
    {
        var tag = (PagesInput.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString();

        return tag switch
        {
            "current" => [_currentPage - 1],
            "odd" => Enumerable.Range(0, _pageCount).Where(index => index % 2 == 0).ToArray(),
            "even" => Enumerable.Range(0, _pageCount).Where(index => index % 2 == 1).ToArray(),
            _ => null,
        };
    }

    private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdatePreview();

    private void UpdatePreview()
    {
        if (!IsLoaded)
        {
            return;
        }

        var pages = SelectedPages();
        var where = pages is null
            ? "todas las páginas"
            : pages.Length == 1 ? $"la página {_currentPage}" : $"{pages.Length} páginas";

        PreviewText.Text = $"Se escribirá «{WatermarkText.Text.Trim()}» en {where}, " +
            $"{OpacityInput.Value:0} % de opacidad y {(SelectedAngle == 0 ? "sin inclinar" : $"{SelectedAngle:0}°")}.";
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (WatermarkText.Text.Trim().Length == 0)
        {
            WatermarkText.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
