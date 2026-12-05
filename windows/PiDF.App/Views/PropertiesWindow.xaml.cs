using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PiDF.App.Views;

/// <summary>Muestra los datos del documento: tamaño de página, metadatos y contenido.</summary>
public partial class PropertiesWindow : Window
{
    public PropertiesWindow(string fileName, IReadOnlyList<(string Label, string Value)> properties)
    {
        InitializeComponent();

        FileNameText.Text = fileName;

        foreach (var (label, value) in properties)
        {
            RowsPanel.Children.Add(BuildRow(label, value));
        }
    }

    /// <summary>Puntos a milímetros, para que el tamaño de página se entienda.</summary>
    public static string PointsToMillimetres(double points) =>
        (points * 25.4 / 72).ToString("0.#", CultureInfo.CurrentCulture) + " mm";

    private static Grid BuildRow(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var caption = new TextBlock
        {
            Text = label,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
        };

        var content = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = string.IsNullOrWhiteSpace(value) ? FontWeights.Normal : FontWeights.SemiBold,
            Opacity = string.IsNullOrWhiteSpace(value) ? 0.5 : 1,
            Foreground = string.IsNullOrWhiteSpace(value)
                ? Brushes.Gray
                : (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"],
        };

        Grid.SetColumn(caption, 0);
        Grid.SetColumn(content, 1);
        grid.Children.Add(caption);
        grid.Children.Add(content);

        return grid;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
