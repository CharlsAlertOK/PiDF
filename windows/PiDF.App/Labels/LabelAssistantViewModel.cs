using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PiDF.App.Settings;
using PiDF.Labels;
using PiDF.Pdfium;
using PiDF.Printing;

namespace PiDF.App.Labels;

/// <summary>
/// Flujo completo de etiquetas: detectar, revisar, imprimir o guardar.
/// </summary>
public sealed partial class LabelAssistantViewModel : ObservableObject, IDisposable
{
    private const double ThumbnailDpi = 44;
    private const double PreviewDpi = 120;

    private readonly byte[] _source;
    private readonly string? _password;
    private readonly AppSettings _settings;
    private readonly SemaphoreSlim _documentGate = new(1, 1);

    private PdfiumDocument? _document;
    private CancellationTokenSource? _scan;
    private int _disposed;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _status = "Pulsa «Escanear documento» para buscar etiquetas.";

    [ObservableProperty]
    private PrinterInfo? _selectedPrinter;

    [ObservableProperty]
    private LabelSizeOption _selectedSize;

    [ObservableProperty]
    private double _margin;

    [ObservableProperty]
    private LabelItemViewModel? _selectedLabel;

    [ObservableProperty]
    private BitmapSource? _preview;

    [ObservableProperty]
    private bool _hasResults;

    public LabelAssistantViewModel(byte[] source, string documentName, AppSettings settings, string? password = null)
    {
        _source = source;
        _password = password;
        _settings = settings;
        DocumentName = documentName;

        SelectedSize = LabelSizeOption.Defaults.FirstOrDefault(
            option => settings.LabelSize is not null
                && Math.Abs(option.Size.WidthPoints - ParseInches(settings.LabelSize)) < 0.5)
            ?? LabelSizeOption.Defaults[0];

        _margin = settings.LabelMargin;

        LoadPrinters();
    }

    public string DocumentName { get; }

    public ObservableCollection<LabelItemViewModel> Labels { get; } = [];

    public ObservableCollection<PrinterInfo> Printers { get; } = [];

    public IReadOnlyList<LabelSizeOption> Sizes { get; } = LabelSizeOption.Defaults;

    public string SelectionSummary
    {
        get
        {
            var selected = Labels.Count(item => item.IsSelected);
            return Labels.Count == 0
                ? "Sin etiquetas"
                : $"{selected} de {Labels.Count} seleccionadas";
        }
    }

    /// <summary>Abre el asistente ya escaneado (al entrar desde el visor).</summary>
    public Task ScanAsync() => ScanCoreAsync();

    private void LoadPrinters()
    {
        try
        {
            foreach (var printer in PrinterService.GetPrinters())
            {
                Printers.Add(printer);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Printing.PrintSystemException)
        {
            Status = $"No se pudieron leer las impresoras: {exception.Message}";
        }

        SelectedPrinter = PrinterService.SuggestLabelPrinter(Printers, _settings.LabelPrinter);
    }

    [RelayCommand]
    private async Task Scan()
    {
        if (IsBusy)
        {
            return;
        }

        _scan?.Cancel();
        _scan = new CancellationTokenSource();
        await ScanCoreAsync(_scan.Token).ConfigureAwait(true);
    }

    private async Task ScanCoreAsync(CancellationToken cancellationToken = default)
    {
        IsBusy = true;
        Labels.Clear();
        SelectedLabel = null;
        Preview = null;
        HasResults = false;

        try
        {
            Status = "Analizando el documento…";

            var settings = new LabelDetectionOptions
            {
                LabelSize = SelectedSize.Size,
                Margin = Margin,
            };

            var found = await Task.Run(
                () => Detect(settings, cancellationToken),
                cancellationToken).ConfigureAwait(true);

            foreach (var candidate in found)
            {
                Labels.Add(new LabelItemViewModel(candidate, DocumentName));
            }

            HasResults = Labels.Count > 0;
            OnPropertyChanged(nameof(SelectionSummary));

            if (Labels.Count == 0)
            {
                Status = "No se encontraron etiquetas: el documento no parece una hoja de etiquetas. Prueba otro tamaño o marca la zona a mano en el visor.";
                return;
            }

            Status = $"{Labels.Count} etiqueta(s) encontradas. Elige una para verla.";
            SelectedLabel = Labels[0];

            await LoadPreviewsAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            Status = "Análisis cancelado.";
        }
        catch (PdfiumException exception)
        {
            Status = $"Error del motor PDF: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<IReadOnlyList<LabelCandidate>> Detect(
        LabelDetectionOptions settings,
        CancellationToken cancellationToken)
    {
        await _documentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _document?.Dispose();
            _document = PdfiumDocument.Load(_source, _password);

            var found = LabelDetector.DetectDocument(_document, settings, cancellationToken: cancellationToken);
            return LabelDetector.Deduplicate(found);
        }
        finally
        {
            _documentGate.Release();
        }
    }

    private async Task LoadPreviewsAsync(CancellationToken cancellationToken)
    {
        foreach (var item in Labels)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var png = await RenderAsync(item.Candidate, ThumbnailDpi, cancellationToken).ConfigureAwait(true);
            if (png is not null)
            {
                item.Thumbnail = PngImage.FromBytes(png);
            }
        }

        await UpdatePreviewAsync(cancellationToken).ConfigureAwait(true);
    }

    private async Task<byte[]?> RenderAsync(LabelCandidate candidate, double dpi, CancellationToken cancellationToken)
    {
        await _documentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_document is null)
            {
                return null;
            }

            return await Task.Run(
                () => LabelRasterizer.RenderRegionPng(_document, candidate, dpi),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _documentGate.Release();
        }
    }

    private async Task UpdatePreviewAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedLabel is null)
        {
            Preview = null;
            return;
        }

        var png = await RenderAsync(SelectedLabel.Candidate, PreviewDpi, cancellationToken).ConfigureAwait(true);
        Preview = png is null ? null : PngImage.FromBytes(png);
    }

    partial void OnSelectedLabelChanged(LabelItemViewModel? value)
    {
        _ = UpdatePreviewAsync();
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var item in Labels)
        {
            item.IsSelected = true;
        }

        OnPropertyChanged(nameof(SelectionSummary));
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var item in Labels)
        {
            item.IsSelected = false;
        }

        OnPropertyChanged(nameof(SelectionSummary));
    }

    [RelayCommand]
    private void ToggleSelection(LabelItemViewModel? item)
    {
        if (item is not null)
        {
            item.IsSelected = !item.IsSelected;
            OnPropertyChanged(nameof(SelectionSummary));
        }
    }

    private List<LabelCandidate> SelectedCandidates()
        => Labels.Where(item => item.IsSelected).Select(item => item.Candidate).ToList();

    /// <summary>Opciones de exportación con la contraseña del documento, si lo abrió con una.</summary>
    private LabelExportOptions Opciones()
        => new() { LabelSize = SelectedSize.Size, Password = _password };

    [RelayCommand]
    private async Task PrintSelected()
    {
        var candidates = SelectedCandidates();
        if (candidates.Count == 0)
        {
            Status = "Selecciona al menos una etiqueta.";
            return;
        }

        IsBusy = true;
        try
        {
            Status = "Preparando la impresión…";

            var pdf = LabelExtractor.CreateDocument(
                _source,
                candidates,
                Opciones());

            var result = await Task.Run(() => PdfPrinter.Print(
                pdf,
                new PrintOptions
                {
                    PrinterName = SelectedPrinter?.Name,
                    LabelSize = SelectedSize.Size,
                    DocumentName = $"{Path.GetFileNameWithoutExtension(DocumentName)} — etiquetas",
                })).ConfigureAwait(true);

            Status = result.Message;

            if (result.Success)
            {
                _settings.LabelPrinter = SelectedPrinter?.Name;
                _settings.LabelSize = $"{SelectedSize.Size.WidthPoints:0}x{SelectedSize.Size.HeightPoints:0}";
                _settings.LabelMargin = Margin;
                _settings.Save();
            }
        }
        catch (PdfiumException exception)
        {
            Status = $"Error al preparar la impresión: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SavePdf()
    {
        var candidates = SelectedCandidates();
        if (candidates.Count == 0)
        {
            Status = "Selecciona al menos una etiqueta.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar etiquetas",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-etiquetas.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var pdf = LabelExtractor.CreateDocument(
                _source,
                candidates,
                Opciones());

            await File.WriteAllBytesAsync(dialog.FileName, pdf).ConfigureAwait(true);
            Status = $"Guardado: {dialog.FileName}";
        }
        catch (IOException exception)
        {
            Status = $"No se pudo guardar: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SavePng()
    {
        var candidates = SelectedCandidates();
        if (candidates.Count == 0)
        {
            Status = "Selecciona al menos una etiqueta.";
            return;
        }

        var dialog = new OpenFolderDialog
        {
            Title = "Carpeta para las imágenes",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var pdf = LabelExtractor.CreateDocument(
                _source,
                candidates,
                Opciones());

            var prefix = Path.GetFileNameWithoutExtension(DocumentName);
            var paths = await Task.Run(
                () => LabelRasterizer.ExportAllPng(pdf, dialog.FolderName, $"{prefix}-etiqueta", 300))
                .ConfigureAwait(true);

            Status = $"Guardadas {paths.Count} imagen(es) en {dialog.FolderName}";
        }
        catch (IOException exception)
        {
            Status = $"No se pudieron guardar las imágenes: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SaveOne(LabelItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar etiqueta",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"{item.SuggestedFileName}.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var pdf = LabelExtractor.CreateDocument(
                _source,
                [item.Candidate],
                Opciones());

            File.WriteAllBytes(dialog.FileName, pdf);
            Status = $"Guardado: {dialog.FileName}";
        }
        catch (IOException exception)
        {
            Status = $"No se pudo guardar: {exception.Message}";
        }
    }

    /// <summary>Copia la etiqueta seleccionada al portapapeles como imagen.</summary>
    [RelayCommand]
    private async Task CopyToClipboard()
    {
        if (Preview is null)
        {
            Status = "No hay ninguna etiqueta seleccionada.";
            return;
        }

        try
        {
            Clipboard.SetImage(Preview);
            Status = "Etiqueta copiada al portapapeles.";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Status = "El portapapeles está ocupado por otra aplicación.";
        }

        await Task.CompletedTask;
    }

    private static double ParseInches(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return -1;
        }

        var normalized = text.Replace('×', 'x').Replace('X', 'x');
        var parts = normalized.Split('x');
        return parts.Length == 2 && double.TryParse(parts[0], out var width) ? width : -1;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _scan?.Cancel();
        _scan?.Dispose();
        _document?.Dispose();
        _documentGate.Dispose();
    }
}
