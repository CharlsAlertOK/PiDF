using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PiDF.App.Settings;
using PiDF.App.ViewModels;
using PiDF.App.Views;
using PiDF.App.Controls;
using PiDF.Printing;

namespace PiDF.App;

public partial class MainWindow : Window
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const double PageSpacing = 16;
    private bool _updatingFromScroll;
    private PiDF.App.Cloud.CloudViewModel? _cloud;

    public MainWindow()
    {
        InitializeComponent();

        var viewModel = new MainViewModel(Dispatcher);
        viewModel.ScrollToPageRequested += ScrollToPage;
        viewModel.FitWidthRequested += ApplyFitWidth;
        viewModel.LabelsRequested += OpenLabelAssistant;
        viewModel.PrintRequested += PrintCurrentDocument;
        viewModel.CloudRequested += OpenCloud;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = viewModel;

        this.ClampToWorkArea();

        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            _cloud?.Dispose();
            viewModel.Dispose();
        };
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // La interfaz es oscura: la barra de título nativa debe acompañarla.
        var handle = new WindowInteropHelper(this).Handle;
        var enabled = 1;
        _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.ViewportWidth = Viewport.ViewportWidth;
        ViewModel.StatusText = "Arrastra un PDF a la ventana o pulsa Abrir.";

        if (App.StartupFiles.Count == 0)
        {
            return;
        }

        try
        {
            await OpenStartupDocumentAsync();
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Windows.Markup.XamlParseException or IOException)
        {
            // Un fallo al abrir la ventana inicial no debe dejar la app muda: se avisa.
            ViewModel.StatusText = $"No se pudo completar el arranque: {exception.Message}";
            throw;
        }
    }

    /// <summary>
    /// Abre el documento de la línea de comandos y, si se pide, las ventanas de
    /// etiquetas o de la nube. Las opciones funcionan aunque no se pase ningún PDF.
    /// </summary>
    public async Task OpenStartupDocumentAsync()
    {
        var path = App.StartupFiles.FirstOrDefault(
            file => File.Exists(file)
                && string.Equals(Path.GetExtension(file), ".pdf", StringComparison.OrdinalIgnoreCase));

        if (path is not null)
        {
            await ViewModel.LoadAsync(path);
        }

        if (path is not null
            && App.StartupFiles.Any(argument => string.Equals(argument, "--labels", StringComparison.OrdinalIgnoreCase)))
        {
            OpenLabelAssistant();
        }

        if (App.StartupFiles.Any(argument => string.Equals(argument, "--cloud", StringComparison.OrdinalIgnoreCase)))
        {
            OpenCloud();
        }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel.ViewportWidth = Viewport.ViewportWidth;
        ViewModel.OnViewportResized();
    }

    private void ApplyFitWidth()
        => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            ViewModel.ViewportWidth = Viewport.ViewportWidth;
            ViewModel.FitWidth();
        }));

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
        {
            return;
        }

        var path = files[0];
        if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            ViewModel.StatusText = "Solo se pueden abrir archivos PDF.";
            return;
        }

        await ViewModel.LoadAsync(path);
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            return;
        }

        ViewModel.StepZoom(e.Delta > 0);
        e.Handled = true;
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        var session = ViewModel.Session;
        if (_updatingFromScroll || session is null)
        {
            return;
        }

        _updatingFromScroll = true;
        try
        {
            var offset = Viewport.VerticalOffset;
            var accumulated = 0d;

            for (var index = 0; index < session.PageCount; index++)
            {
                accumulated += (session.Pages[index].Height * ViewModel.Zoom) + PageSpacing;
                if (offset < accumulated)
                {
                    ViewModel.SetCurrentPageFromScroll(index);
                    return;
                }
            }

            ViewModel.SetCurrentPageFromScroll(session.PageCount - 1);
        }
        finally
        {
            _updatingFromScroll = false;
        }
    }

    private void ScrollToPage(int pageIndex)
    {
        var session = ViewModel.Session;
        if (session is null)
        {
            return;
        }

        var offset = 0d;
        for (var index = 0; index < pageIndex && index < session.PageCount; index++)
        {
            offset += (session.Pages[index].Height * ViewModel.Zoom) + PageSpacing;
        }

        Viewport.ScrollToVerticalOffset(offset);
    }

    private void OpenLabelAssistant()
    {
        var content = ViewModel.Content;
        if (content is null)
        {
            ViewModel.StatusText = "Abre un PDF antes de usar el asistente de etiquetas.";
            return;
        }

        var settings = AppSettings.Load();
        var window = new LabelAssistantWindow(content, ViewModel.DocumentName, settings)
        {
            Owner = this,
        };

        window.ShowDialog();
    }

    private void OnPageSelectionCompleted(object? sender, PageSelectionEventArgs e)
        => ViewModel.SetCropSelection(e.PageIndex, e.ToRect());

    private void OnPageTextSelectionChanged(object? sender, PageTextSelectionEventArgs e)
        => ViewModel.SetTextSelection(e.PageIndex, e.Start, e.Length);

    /// <summary>
    /// La ventana de la nube se abre sin bloquear, y el modelo se conserva para que el
    /// servidor de impresión siga funcionando aunque se cierre la ventana.
    /// </summary>
    private void OpenCloud()
    {
        _cloud ??= new PiDF.App.Cloud.CloudViewModel(AppSettings.Load());
        new CloudWindow(_cloud) { Owner = this }.Show();
        ViewModel.StatusText = "Ventana de la nube abierta.";
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsSearchOpen) && ViewModel.IsSearchOpen)
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() =>
                {
                    SearchBox.Focus();
                    SearchBox.SelectAll();
                }));
        }

        if (e.PropertyName == nameof(MainViewModel.CurrentPage))
        {
            SyncThumbnailSelection();
        }
    }

    private bool _syncingThumbnails;

    private void SyncThumbnailSelection()
    {
        if (_syncingThumbnails || ViewModel.Session is null)
        {
            return;
        }

        _syncingThumbnails = true;
        try
        {
            var index = ViewModel.CurrentPage - 1;
            if (index >= 0 && index < ThumbnailsList.Items.Count && ThumbnailsList.SelectedIndex != index)
            {
                ThumbnailsList.SelectedIndex = index;
                ThumbnailsList.ScrollIntoView(ThumbnailsList.SelectedItem);
            }
        }
        finally
        {
            _syncingThumbnails = false;
        }
    }

    private void OnThumbnailSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingThumbnails || ThumbnailsList.SelectedIndex < 0)
        {
            return;
        }

        ViewModel.SelectPage(ThumbnailsList.SelectedIndex);
    }

    /// <summary>
    /// Atajos del visor. Se comprueba el foco para no romper los atajos normales de
    /// los cuadros de texto (copiar o seleccionar todo dentro de un campo).
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        var shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        var inTextBox = Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase;

        switch (e.Key)
        {
            case Key.F when control:
                ViewModel.OpenSearch();
                e.Handled = true;
                return;

            case Key.F3:
                if (shift)
                {
                    ViewModel.SearchPreviousCommand.Execute(null);
                }
                else
                {
                    ViewModel.SearchNextCommand.Execute(null);
                }

                e.Handled = true;
                return;

            case Key.Escape when ViewModel.IsSearchOpen:
                ViewModel.CloseSearchCommand.Execute(null);
                e.Handled = true;
                return;

            case Key.Escape when ViewModel.HasTextSelection:
                ViewModel.ClearTextSelectionCommand.Execute(null);
                e.Handled = true;
                return;

            case Key.C when control && !inTextBox:
                ViewModel.CopySelectionCommand.Execute(null);
                e.Handled = true;
                return;

            case Key.A when control && !inTextBox:
                _ = ViewModel.SelectAllTextAsync();
                e.Handled = true;
                return;
        }
    }

    private async void PrintCurrentDocument()
    {
        var content = ViewModel.Content;
        if (content is null)
        {
            ViewModel.StatusText = "Abre un PDF antes de imprimir.";
            return;
        }

        try
        {
            var result = await Task.Run(() => PdfPrinter.Print(
                content,
                new PrintOptions
                {
                    ShowDialog = true,
                    DocumentName = ViewModel.DocumentName,
                    Password = null,
                })).ConfigureAwait(true);

            ViewModel.StatusText = result.Message;
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            ViewModel.StatusText = $"No se pudo imprimir: {exception.Message}";
        }
    }
}
