using System.Windows;
using PiDF.App.Labels;

namespace PiDF.App.Views;

/// <summary>Asistente para detectar, revisar e imprimir etiquetas.</summary>
public partial class LabelAssistantWindow : Window
{
    public LabelAssistantWindow(byte[] source, string documentName, Settings.AppSettings settings, string? password = null)
    {
        InitializeComponent();

        DataContext = new LabelAssistantViewModel(source, documentName, settings, password);

        this.ClampToWorkArea();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private LabelAssistantViewModel ViewModel => (LabelAssistantViewModel)DataContext;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        await ViewModel.ScanAsync();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        Closed -= OnClosed;
        ViewModel.Dispose();
    }
}
