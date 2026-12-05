using System.Globalization;
using System.Windows;
using PiDF.Pdf;

namespace PiDF.App.Views;

/// <summary>Ventana de solo lectura con las diferencias entre el documento abierto y otro.</summary>
public partial class CompareWindow : Window
{
    public CompareWindow(IReadOnlyList<PageDifference> differences, string otherName)
    {
        InitializeComponent();

        Pages = differences
            .Select(difference => new CompareRow
            {
                Title = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Página {difference.PageNumber} · {difference.Removed.Count} quitada(s) · {difference.Added.Count} añadida(s)"),
                Removed = difference.Removed,
                Added = difference.Added,
            })
            .ToList();

        SummaryText.Text = differences.Count == 0
            ? $"«{otherName}» tiene el mismo texto que el documento abierto."
            : $"Comparado con «{otherName}»: {differences.Count} página(s) con cambios.";

        DataContext = this;
    }

    public IReadOnlyList<CompareRow> Pages { get; }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

/// <summary>Una página del informe de comparación.</summary>
public sealed class CompareRow
{
    public required string Title { get; init; }

    public required IReadOnlyList<string> Removed { get; init; }

    public required IReadOnlyList<string> Added { get; init; }
}
