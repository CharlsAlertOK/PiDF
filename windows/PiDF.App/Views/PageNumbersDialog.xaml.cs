using System.Globalization;
using System.Windows;
using PiDF.Pdfium;

namespace PiDF.App.Views;

/// <summary>
/// Pide los datos de la numeración con casillas y números, sin formatos que haya que
/// aprenderse: desde qué número empieza, cuántas páginas hay, dónde va y cuánto margen.
/// </summary>
public partial class PageNumbersDialog : Window
{
    public PageNumbersDialog()
        : this(1, null)
    {
    }

    /// <param name="pageCount">Páginas del documento; se usan para el total.</param>
    /// <param name="previous">Numeración anterior, si se está cambiando.</param>
    public PageNumbersDialog(int pageCount, PageNumberOptions? previous)
    {
        InitializeComponent();

        TotalInput.Text = Math.Max(1, pageCount).ToString(CultureInfo.CurrentCulture);

        if (previous is not null)
        {
            StartInput.Text = previous.StartAt.ToString(CultureInfo.CurrentCulture);
            MarginInput.Text = previous.Margin.ToString("0.#", CultureInfo.CurrentCulture);
            SizeInput.Text = previous.FontSize.ToString("0.#", CultureInfo.CurrentCulture);
            ShowTotalInput.IsChecked = previous.Format.Contains("{total}", StringComparison.Ordinal);

            for (var i = 0; i < PositionInput.Items.Count; i++)
            {
                if (PositionInput.Items[i] is System.Windows.Controls.ComboBoxItem item
                    && string.Equals(item.Tag?.ToString(), previous.Position.ToString(), StringComparison.Ordinal))
                {
                    PositionInput.SelectedIndex = i;
                    break;
                }
            }
        }

        Loaded += (_, _) =>
        {
            StartInput.Focus();
            StartInput.SelectAll();
        };
    }

    /// <summary>Opciones listas para <see cref="PdfStamping.AddPageNumbers"/>.</summary>
    public PageNumberOptions Options => new()
    {
        Format = ShowTotalInput.IsChecked == true ? "{n} / {total}" : "{n}",
        FontSize = ParseDouble(SizeInput.Text, 10, 4, 72),
        Margin = ParseDouble(MarginInput.Text, 28, 0, 200),
        StartAt = (int)ParseDouble(StartInput.Text, 1, 1, 99999),
        Position = SelectedPosition(),
    };

    /// <summary>Si hay que borrar la numeración anterior antes de escribir la nueva.</summary>
    public bool ReplacePrevious => ReplaceInput.IsChecked == true;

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
