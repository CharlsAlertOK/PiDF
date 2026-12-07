using System.Globalization;
using System.Windows;
using PiDF.App.Settings;
using PiDF.Printing;

namespace PiDF.App.Views;

/// <summary>
/// Asigna un papel a cada impresora: una para las etiquetas y otra para los documentos. Se
/// guarda en las preferencias, así imprimir una etiqueta no pregunta cada vez.
/// </summary>
public partial class PrintersWindow : Window
{
    private const string PreguntarCadaVez = "(preguntar cada vez)";
    private const string Predeterminada = "(la predeterminada de Windows)";

    private static readonly (string Name, double Width, double Height)[] Sizes =
    [
        ("4 × 6 pulgadas (etiqueta estándar)", 4, 6),
        ("6 × 4 pulgadas (apaisada)", 6, 4),
        ("4 × 4 pulgadas", 4, 4),
        ("4 × 3 pulgadas", 4, 3),
        ("4 × 2 pulgadas", 4, 2),
        ("2 × 1 pulgadas", 2, 1),
    ];

    private readonly AppSettings _settings;
    private readonly List<PrinterRow> _rows = [];
    private readonly List<PrinterInfo> _printers;

    public PrintersWindow(AppSettings settings)
    {
        InitializeComponent();

        _settings = settings;
        _printers = [.. PrinterService.GetPrinters()];

        foreach (var printer in _printers)
        {
            _rows.Add(new PrinterRow
            {
                Name = printer.Name,
                Detail = Describe(printer),
            });
        }

        PrintersList.ItemsSource = _rows;
        EmptyText.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        LabelPrinterInput.Items.Add(new Choice(PreguntarCadaVez, null));
        DocumentPrinterInput.Items.Add(new Choice(Predeterminada, null));

        foreach (var printer in _printers)
        {
            LabelPrinterInput.Items.Add(new Choice(printer.DisplayName, printer.Name));
            DocumentPrinterInput.Items.Add(new Choice(printer.DisplayName, printer.Name));
        }

        LabelPrinterInput.SelectedItem = Find(LabelPrinterInput, settings.LabelPrinter) ?? LabelPrinterInput.Items[0];
        DocumentPrinterInput.SelectedItem = Find(DocumentPrinterInput, settings.DocumentPrinter) ?? DocumentPrinterInput.Items[0];

        foreach (var size in Sizes)
        {
            LabelSizeInput.Items.Add($"{size.Name}");
        }

        var actual = settings.ResolveLabelSize();
        var indice = Array.FindIndex(Sizes, size =>
            Math.Abs(size.Width - actual.WidthPoints / 72) < 0.05
            && Math.Abs(size.Height - actual.HeightPoints / 72) < 0.05);

        LabelSizeInput.SelectedIndex = indice >= 0 ? indice : 0;
    }

    private static string Describe(PrinterInfo printer)
    {
        var partes = new List<string>(3);

        if (printer.IsDefault)
        {
            partes.Add("predeterminada");
        }

        partes.Add(printer.SupportsLabels ? "parece de etiquetas" : "documentos");
        partes.Add(printer.IsOffline ? "desconectada" : "lista");

        return string.Join(" · ", partes);
    }

    private static Choice? Find(System.Windows.Controls.ComboBox combo, string? name)
        => combo.Items.OfType<Choice>().FirstOrDefault(
            choice => string.Equals(choice.Value, name, StringComparison.OrdinalIgnoreCase));

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        _settings.LabelPrinter = (LabelPrinterInput.SelectedItem as Choice)?.Value;
        _settings.DocumentPrinter = (DocumentPrinterInput.SelectedItem as Choice)?.Value;

        if (LabelSizeInput.SelectedIndex >= 0 && LabelSizeInput.SelectedIndex < Sizes.Length)
        {
            var size = Sizes[LabelSizeInput.SelectedIndex];
            _settings.StoreLabelSize(PiDF.Labels.LabelSize.FromInches(size.Width, size.Height));
        }

        _settings.Save();
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>Opción del desplegable: texto visible y nombre real de la impresora.</summary>
    private sealed record Choice(string Text, string? Value)
    {
        public override string ToString() => Text;
    }

    /// <summary>Fila de la lista de impresoras detectadas.</summary>
    private sealed class PrinterRow
    {
        public required string Name { get; init; }

        public required string Detail { get; init; }
    }
}
