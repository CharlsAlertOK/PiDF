using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace PiDF.App.Views;

/// <summary>
/// Pregunta cómo dividir el documento: una página por archivo, partes iguales o los
/// tramos que escriba el usuario.
/// </summary>
public partial class SplitDialog : Window
{
    private readonly int _pageCount;

    public SplitDialog(int pageCount)
    {
        InitializeComponent();

        _pageCount = Math.Max(1, pageCount);
        SummaryText.Text = _pageCount == 1
            ? "El documento tiene una sola página: no hay nada que dividir."
            : $"El documento tiene {_pageCount} páginas. ¿Cómo quieres dividirlo?";

        ChunkSizeInput.Text = Math.Clamp(_pageCount / 2, 1, _pageCount).ToString(CultureInfo.CurrentCulture);
        RangesInput.Text = BuildHalfRanges();
    }

    /// <summary>Tramos elegidos, en orden: cada uno es (primera página, última página) con base 1.</summary>
    public IReadOnlyList<(int First, int Last)> Ranges { get; private set; } = [];

    /// <summary>Si hay que abrir la carpeta al terminar.</summary>
    public bool OpenFolder => OpenFolderCheck.IsChecked == true;

    /// <summary>«1-5, 6-10» que parte el documento por la mitad, como sugerencia inicial.</summary>
    private string BuildHalfRanges()
    {
        if (_pageCount <= 1)
        {
            return "1";
        }

        var mitad = (_pageCount + 1) / 2;
        return $"1-{mitad}, {mitad + 1}-{_pageCount}";
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (ChunksPanel is null || RangesPanel is null)
        {
            return;
        }

        ChunksPanel.Visibility = ChunksOption.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        RangesPanel.Visibility = RangesOption.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (TryReadRanges(out var tramos, out var error))
        {
            Ranges = tramos;
            DialogResult = true;
            return;
        }

        ErrorText.Text = error;
        ErrorText.Visibility = Visibility.Visible;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private bool TryReadRanges(out List<(int First, int Last)> tramos, out string error)
    {
        tramos = [];
        error = string.Empty;

        if (EveryPageOption.IsChecked == true)
        {
            for (var pagina = 1; pagina <= _pageCount; pagina++)
            {
                tramos.Add((pagina, pagina));
            }

            return true;
        }

        if (ChunksOption.IsChecked == true)
        {
            if (!int.TryParse(ChunkSizeInput.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var tamano)
                || tamano < 1)
            {
                error = "Escribe cuántas páginas quieres en cada archivo (un número mayor que cero).";
                return false;
            }

            for (var inicio = 1; inicio <= _pageCount; inicio += tamano)
            {
                tramos.Add((inicio, Math.Min(inicio + tamano - 1, _pageCount)));
            }

            return true;
        }

        return TryParseRanges(RangesInput.Text, out tramos, out error);
    }

    /// <summary>Lee textos como «1-5, 6-10, 11» y comprueba que las páginas existen.</summary>
    private bool TryParseRanges(string texto, out List<(int First, int Last)> tramos, out string error)
    {
        tramos = [];
        error = string.Empty;

        foreach (var trozo in texto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partes = trozo.Split('-', StringSplitOptions.TrimEntries);

            if (partes.Length is 0 or > 2
                || !int.TryParse(partes[0], NumberStyles.Integer, CultureInfo.CurrentCulture, out var primera))
            {
                error = $"No entendí «{trozo}». Se escribe así: 1-5, 6-10, 11.";
                return false;
            }

            var ultima = primera;
            if (partes.Length == 2
                && !int.TryParse(partes[1], NumberStyles.Integer, CultureInfo.CurrentCulture, out ultima))
            {
                error = $"No entendí «{trozo}». Se escribe así: 1-5, 6-10, 11.";
                return false;
            }

            if (primera < 1 || ultima < primera || ultima > _pageCount)
            {
                error = $"El tramo «{trozo}» se sale del documento (tiene {_pageCount} páginas).";
                return false;
            }

            tramos.Add((primera, ultima));
        }

        if (tramos.Count == 0)
        {
            error = "Escribe al menos un tramo, por ejemplo 1-5, 6-10.";
            return false;
        }

        return true;
    }
}
