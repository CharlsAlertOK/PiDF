using System.Globalization;
using System.Windows;
using PiDF.Cloud;

namespace PiDF.App.Views;

/// <summary>Muestra la traza de un trabajo de impresión, del primer estado al último.</summary>
public partial class JobHistoryWindow : Window
{
    public JobHistoryWindow(string title, string subtitle, IReadOnlyList<CloudJobEvent> events)
    {
        InitializeComponent();

        TitleText.Text = title;
        SubtitleText.Text = subtitle;

        var rows = events
            .Select(item => new
            {
                Time = item.CreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                item.Status,
                Detail = string.IsNullOrWhiteSpace(item.Detail) ? "(sin detalle)" : item.Detail,
                Actor = item.Actor is { Length: > 0 } actor ? $"por {actor}" : string.Empty,
            })
            .ToArray();

        EventsList.ItemsSource = rows;

        if (rows.Length == 0)
        {
            SubtitleText.Text = subtitle + " · todavía no hay eventos registrados";
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
