using System.Windows;
using System.Windows.Controls;
using PiDF.App.Ocr;

namespace PiDF.App.Views;

/// <summary>Pide qué páginas reconocer, en qué idioma y si se añade la capa de texto.</summary>
public partial class OcrDialog : Window
{
    public OcrDialog(int currentPage, int pageCount)
    {
        InitializeComponent();

        var scope = (ComboBoxItem)ScopeInput.Items[0];
        scope.Content = pageCount > 1
            ? $"Todo el documento ({pageCount} páginas)"
            : "Todo el documento";

        foreach (var language in OcrService.OwnLanguages)
        {
            LanguageInput.Items.Add(new ComboBoxItem
            {
                Content = LanguageNames.TryGetValue(language, out var name) ? $"{name} ({language})" : language,
                Tag = language,
            });
        }

        if (LanguageInput.Items.Count == 1)
        {
            // Solo hay un idioma instalado: no tiene sentido ofrecer la detección.
            LanguageInput.SelectedIndex = 0;
        }

        EngineText.Text = OcrService.OwnEngineProblemMessage
            ?? $"Motor: {OcrService.EngineName}. Página actual: {currentPage} de {pageCount}.";
    }

    /// <summary>Reconoce solo la página actual.</summary>
    public bool OnlyCurrentPage => (ScopeInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() == "current";

    /// <summary>Idioma elegido, o <c>null</c> para detectarlo solo.</summary>
    public string? SelectedLanguage => (LanguageInput.SelectedItem as ComboBoxItem)?.Tag?.ToString() is { Length: > 0 } tag &&
        tag != "auto"
            ? tag
            : null;

    /// <summary>Si se debe escribir la capa de texto invisible.</summary>
    public bool AddTextLayer => TextLayerCheck.IsChecked == true;

    private static readonly Dictionary<string, string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["spa"] = "Español",
        ["eng"] = "Inglés",
        ["fra"] = "Francés",
        ["deu"] = "Alemán",
        ["ita"] = "Italiano",
        ["por"] = "Portugués",
        ["nld"] = "Neerlandés",
        ["rus"] = "Ruso",
        ["jpn"] = "Japonés",
        ["chi_sim"] = "Chino simplificado",
        ["chi_tra"] = "Chino tradicional",
        ["ara"] = "Árabe",
    };

    private void OnAccept(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
