using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PiDF.App.Controls;
using PiDF.App.Labels;
using PiDF.App.Ocr;
using PiDF.App.Rendering;
using PiDF.App.Services;
using PiDF.PdfWrite;
using PiDF.App.Settings;
using PiDF.App.Views;
using PiDF.Annotations;
using PiDF.Labels;
using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.Printing;

namespace PiDF.App.ViewModels;

/// <summary>Estado de la ventana principal y comandos de nivel de documento.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly double[] ZoomStops =
    [
        0.05, 0.10, 0.15, 0.25, 0.33, 0.50, 0.67, 0.75, 1.00, 1.25,
        1.50, 2.00, 3.00, 4.00, 6.00, 8.00, 12.00, 16.00, 24.00, 32.00, 48.00, 64.00,
    ];

    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings = AppSettings.Load();

    private byte[]? _content;
    private string? _password;
    private bool _fitWidthMode;

    [ObservableProperty]
    private PdfDocumentSession? _session;

    [ObservableProperty]
    private double _zoom = 1.0;

    [ObservableProperty]
    private string _statusText = "Arrastra un PDF a la ventana o pulsa Abrir.";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _windowTitle = "πDF";

    [ObservableProperty]
    private int _currentPage = 1;

    [ObservableProperty]
    private double _viewportWidth;

    [ObservableProperty]
    private bool _isModified;

    /// <summary>Modo de selección de zona con el ratón.</summary>
    [ObservableProperty]
    private bool _isSelectionMode;

    /// <summary>Modo de selección de una zona para redactar (borrar su contenido).</summary>
    [ObservableProperty]
    private bool _isRedactionMode;

    /// <summary>Modo de selección de una zona para crear un campo de formulario.</summary>
    [ObservableProperty]
    private bool _isFieldMode;

    /// <summary>Modo de selección de la zona donde va la firma con certificado.</summary>
    [ObservableProperty]
    private bool _isSignatureMode;

    /// <summary>Modo de selección de la zona donde se va a escribir texto nuevo.</summary>
    [ObservableProperty]
    private bool _isTextMode;

    /// <summary>Modo de selección de la zona que se tapa con un relleno blanco.</summary>
    [ObservableProperty]
    private bool _isCoverMode;

    /// <summary>Modo para arrastrar una imagen que ya está en la página.</summary>
    [ObservableProperty]
    private bool _isImageMoveMode;

    /// <summary>Modo de selección de la zona donde se pone un enlace.</summary>
    [ObservableProperty]
    private bool _isLinkMode;

    /// <summary>Herramienta de mano: seleccionar y arrastrar objetos de la página.</summary>
    [ObservableProperty]
    private bool _isHandMode;

    /// <summary>Enciende o apaga la mano. Se usa desde un botón normal, no desde un ToggleButton.</summary>
    [RelayCommand]
    private void ToggleHandMode()
    {
        IsHandMode = !IsHandMode;
    }

    partial void OnIsHandModeChanged(bool value)
    {
        if (value)
        {
            // La mano manda: se apagan las herramientas que también usan el arrastre.
            ClearAnnotationTool();
            IsTextMode = false;
            IsCoverMode = false;
            IsSelectionMode = false;
            IsFieldMode = false;
            IsSignatureMode = false;
            IsRedactionMode = false;
            IsImageMoveMode = false;
            IsLinkMode = false;
            IsAreaSelectMode = false;

            StatusText = HasPendingArea
                ? "Mano activa: arrastra dentro de la zona marcada para mover todo el bloque de una vez. Vuelve a pulsar «Mover» para soltarla."
                : "Mano activa: arrastra una imagen, una firma o un recuadro y suéltalo donde quieras. Vuelve a pulsar «Mover» para soltarla.";
        }
        else
        {
            StatusText = "Mano desactivada.";
        }
    }

    /// <summary>Última numeración aplicada en esta sesión, para poder cambiarla sin duplicarla.</summary>
    private PageNumberOptions? _lastPageNumbers;

    /// <summary>Dirección web que se va a poner en el enlace pendiente.</summary>
    [ObservableProperty]
    private string _pendingLinkUri = string.Empty;

    /// <summary>Sección abierta en la ventana.</summary>
    [ObservableProperty]
    private AppSection _activeSection = AppSection.View;

    public bool IsViewSection
    {
        get => ActiveSection == AppSection.View;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.View;
            }
        }
    }

    public bool IsEditSection
    {
        get => ActiveSection == AppSection.Edit;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Edit;
            }
        }
    }

    public bool IsCommentSection
    {
        get => ActiveSection == AppSection.Comment;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Comment;
            }
        }
    }

    public bool IsPageSection
    {
        get => ActiveSection == AppSection.Page;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Page;
            }
        }
    }

    public bool IsProtectSection
    {
        get => ActiveSection == AppSection.Protect;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Protect;
            }
        }
    }

    public bool IsConvertSection
    {
        get => ActiveSection == AppSection.Convert;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Convert;
            }
        }
    }

    public bool IsCloudSection
    {
        get => ActiveSection == AppSection.Cloud;
        set
        {
            if (value)
            {
                ActiveSection = AppSection.Cloud;
            }
        }
    }

    partial void OnActiveSectionChanged(AppSection value)
    {
        OnPropertyChanged(nameof(IsViewSection));
        OnPropertyChanged(nameof(IsEditSection));
        OnPropertyChanged(nameof(IsCommentSection));
        OnPropertyChanged(nameof(IsPageSection));
        OnPropertyChanged(nameof(IsProtectSection));
        OnPropertyChanged(nameof(IsConvertSection));
        OnPropertyChanged(nameof(IsCloudSection));

        // Al cambiar de pestaña se apaga la herramienta que ya no se ve, para no dejar el
        // cursor en un modo invisible. Lo marcado (la zona de recorte, por ejemplo) se conserva.
        if (value != AppSection.Page)
        {
            IsSelectionMode = false;
        }

        if (value != AppSection.Edit)
        {
            IsFieldMode = false;
            IsTextMode = false;
            IsCoverMode = false;
            IsImageMoveMode = false;
        }

        if (value != AppSection.Protect)
        {
            IsRedactionMode = false;
            IsSignatureMode = false;
        }

        if (value != AppSection.Comment)
        {
            ClearAnnotationTool();
        }
    }

    /// <summary>Zona marcada para escribir texto, pendiente de confirmar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingText;

    /// <summary>Zona marcada para tapar con un relleno, pendiente de confirmar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingCover;

    /// <summary>Zona marcada para firmar con certificado, pendiente de confirmar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingSignature;

    /// <summary>Zona marcada para crear un campo, pendiente de confirmar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingField;

    /// <summary>Zona marcada para redactar, pendiente de confirmar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingRedaction;

    /// <summary>Zona recortada pendiente de imprimir o guardar.</summary>
    [ObservableProperty]
    private CropSelection? _pendingCrop;

    /// <summary>Zona marcada para copiar, cortar o borrar lo que hay dentro.</summary>
    [ObservableProperty]
    private CropSelection? _pendingArea;

    /// <summary>Ajusta la zona arrastrada a la proporción de la etiqueta.</summary>
    [ObservableProperty]
    private bool _snapCropToLabel = true;

    /// <summary>Texto seleccionado con el ratón.</summary>
    [ObservableProperty]
    private PdfTextSelection? _textSelection;

    /// <summary>Texto de la selección actual, listo para copiar.</summary>
    [ObservableProperty]
    private string _selectedText = string.Empty;

    /// <summary>Texto que se está buscando.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>La barra de búsqueda está visible.</summary>
    [ObservableProperty]
    private bool _isSearchOpen;

    /// <summary>El panel de miniaturas está visible.</summary>
    [ObservableProperty]
    private bool _isThumbnailsVisible;

    /// <summary>Resultado de la búsqueda, por ejemplo «3 de 12».</summary>
    [ObservableProperty]
    private string _searchStatus = string.Empty;

    /// <summary>Coincidencias que las páginas deben resaltar.</summary>
    [ObservableProperty]
    private IReadOnlyList<PdfSearchHighlight>? _searchHighlights;

    private IReadOnlyList<PdfSearchHit> _searchHits = [];
    private int _searchHitIndex = -1;
    private string _searchQuery = string.Empty;

    private readonly PiDF.App.Cloud.CloudViewModel? _cloud;

    public MainViewModel(Dispatcher dispatcher, PiDF.App.Cloud.CloudViewModel? cloud = null)
    {
        _dispatcher = dispatcher;
        _cloud = cloud;

        foreach (var reciente in RecentDocuments.Load())
        {
            RecentDocumentsItems.Add(reciente);
        }

        if (_cloud is not null)
        {
            _cloud.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(PiDF.App.Cloud.CloudViewModel.IsSignedIn)
                    or nameof(PiDF.App.Cloud.CloudViewModel.AccountText))
                {
                    OnPropertyChanged(nameof(CloudSummary));
                    OnPropertyChanged(nameof(CloudSignedIn));
                    OnPropertyChanged(nameof(AccountInitial));
                }
            };
        }
    }

    /// <summary>Últimos documentos abiertos, con el sitio del que salieron.</summary>
    public System.Collections.ObjectModel.ObservableCollection<RecentDocument> RecentDocumentsItems { get; } = [];

    /// <summary>Trabajos de la nube de la cuenta, para abrirlos desde el inicio.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PiDF.App.Cloud.CloudJobItem>? CloudJobs => _cloud?.Jobs;

    /// <summary>Resumen de la cuenta para el inicio: correo y plan, o «sin sesión».</summary>
    public string CloudSummary => _cloud is null
        ? "Sin nube configurada."
        : _cloud.IsSignedIn
            ? _cloud.AccountText
            : "Sin sesión: entra en la nube para imprimir a distancia y ver tus documentos.";

    /// <summary>Hay sesión abierta en la nube.</summary>
    public bool CloudSignedIn => _cloud?.IsSignedIn == true;

    /// <summary>Cuenta y nube, para el botón redondo de la cabecera.</summary>
    public PiDF.App.Cloud.CloudViewModel? Cloud => _cloud;

    /// <summary>Inicial del correo, para el avatar de la cabecera.</summary>
    public string AccountInitial => _cloud?.Account is { } cuenta ? cuenta.Initial : "π";

    /// <summary>El usuario pidió ver la cuenta y la licencia.</summary>
    public event Action? AccountRequested;

    [RelayCommand]
    private void ShowCloud() => CloudRequested?.Invoke();

    [RelayCommand]
    private void ShowAccount() => AccountRequested?.Invoke();

    /// <summary>Apunta el documento en el historial del inicio.</summary>
    private void Remember(string name, string? path, string? cloudPath, string origin)
    {
        var existente = RecentDocumentsItems.FirstOrDefault(otro =>
            string.Equals(otro.Path, path, StringComparison.OrdinalIgnoreCase)
            && string.Equals(otro.CloudStoragePath, cloudPath, StringComparison.OrdinalIgnoreCase));

        if (existente is not null)
        {
            RecentDocumentsItems.Remove(existente);
        }

        RecentDocumentsItems.Insert(0, new RecentDocument
        {
            Name = name,
            Path = path,
            CloudStoragePath = cloudPath,
            Origin = origin,
            OpenedAt = DateTimeOffset.Now,
        });

        while (RecentDocumentsItems.Count > 15)
        {
            RecentDocumentsItems.RemoveAt(RecentDocumentsItems.Count - 1);
        }

        RecentDocuments.Save(RecentDocumentsItems);
    }

    [RelayCommand]
    private async Task OpenRecentAsync(RecentDocument? item)
    {
        if (item is null)
        {
            return;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(item.Path) && File.Exists(item.Path))
            {
                await LoadAsync(item.Path).ConfigureAwait(true);
                return;
            }

            if (!string.IsNullOrWhiteSpace(item.CloudStoragePath)
                && _cloud?.Client is { IsSignedIn: true } cliente)
            {
                await DescargarYAbrirAsync(cliente, item.CloudStoragePath, item.Name).ConfigureAwait(true);
                return;
            }

            StatusText = $"«{item.Name}» ya no está donde estaba.";
            RecentDocumentsItems.Remove(item);
            RecentDocuments.Save(RecentDocumentsItems);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PdfiumException)
        {
            StatusText = $"No se pudo abrir «{item.Name}»: {exception.Message}";
        }
    }

    /// <summary>Abre en el editor un trabajo de la nube y lo apunta en el historial.</summary>
    [RelayCommand]
    private async Task OpenCloudJobAsync(PiDF.App.Cloud.CloudJobItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (_cloud?.Client is not { IsSignedIn: true } cliente)
        {
            StatusText = "Entra en la nube para abrir sus documentos.";
            CloudRequested?.Invoke();
            return;
        }

        try
        {
            await DescargarYAbrirAsync(cliente, item.Job.StoragePath, item.Job.FileName).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is PiDF.Cloud.CloudException or IOException or PdfiumException)
        {
            StatusText = $"No se pudo abrir desde la nube: {exception.Message}";
        }
    }

    private async Task DescargarYAbrirAsync(PiDF.Cloud.SupabaseClient cliente, string storagePath, string nombre)
    {
        IsBusy = true;
        try
        {
            StatusText = $"Descargando «{nombre}» de la nube…";

            var content = await cliente.DownloadFileAsync(
                PiDF.Cloud.CloudPrintService.BucketName,
                storagePath,
                CancellationToken.None).ConfigureAwait(true);

            var carpeta = Path.Combine(Path.GetTempPath(), "PiDF");
            Directory.CreateDirectory(carpeta);

            var ruta = Path.Combine(carpeta, Path.GetFileName(nombre));
            await File.WriteAllBytesAsync(ruta, content).ConfigureAwait(true);

            await LoadAsync(ruta).ConfigureAwait(true);
            Remember(nombre, ruta, storagePath, "nube");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public System.Collections.ObjectModel.ObservableCollection<PdfPageItem> Pages { get; } = [];

    public string? FilePath { get; private set; }

    /// <summary>Bytes del documento actual, con los cambios aplicados.</summary>
    public byte[]? Content => _content;

    public bool HasDocument => Session is not null;

    public bool HasPassword => _password is not null;

    /// <summary>Contraseña de apertura del documento, para las herramientas que lo abren aparte.</summary>
    public string? Password => _password;

    public string ZoomText => Zoom.ToString("P0", CultureInfo.CurrentCulture);

    public string PageIndicator => Session is null ? string.Empty : $"de {Session.PageCount}";

    public string DocumentName => FilePath is null ? "Sin título" : Path.GetFileName(FilePath);

    /// <summary>La vista desplaza el documento a la página indicada.</summary>
    public event Action<int>? ScrollToPageRequested;

    /// <summary>La vista debe recalcular "ajustar ancho" cuando el diseño ya está medido.</summary>
    public event Action? FitWidthRequested;

    /// <summary>El usuario pidió abrir el asistente de etiquetas.</summary>
    public event Action? LabelsRequested;

    /// <summary>El usuario pidió imprimir el documento actual.</summary>
    public event Action? PrintRequested;

    /// <summary>El usuario pidió abrir la ventana de la nube.</summary>
    public event Action? CloudRequested;

    [RelayCommand]
    public async Task OpenAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Abrir PDF",
            Filter = "Documentos PDF (*.pdf)|*.pdf|Todos los archivos (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog() == true)
        {
            await LoadAsync(dialog.FileName).ConfigureAwait(true);
        }
    }

    public async Task LoadAsync(string path)
    {
        string? password = null;

        for (var attempt = 0; attempt < 3; attempt++)
        {
            IsBusy = true;
            StatusText = $"Abriendo {Path.GetFileName(path)}…";

            try
            {
                var reloj = System.Diagnostics.Stopwatch.StartNew();
                var content = await File.ReadAllBytesAsync(path).ConfigureAwait(true);
                var leido = reloj.ElapsedMilliseconds;

                var session = await PdfDocumentSession
                    .OpenAsync(path, content, password, _dispatcher)
                    .ConfigureAwait(true);

                Traza($"abrir {Path.GetFileName(path)}: {content.Length / 1024} KB, lectura {leido} ms, apertura {reloj.ElapsedMilliseconds - leido} ms, {session.PageCount} páginas");

                FilePath = path;
                _password = password;
                _content = content;
                ReplaceSession(session, resetView: true);
                IsModified = false;
                IsThumbnailsVisible = true;
                UpdateTitle();
                StatusText = $"{session.PageCount} página(s) · PDFium";
                Remember(Path.GetFileName(path), path, null, "local");
                return;
            }
            catch (PdfiumException exception) when (exception.IsPasswordError)
            {
                password = PasswordDialog.Ask(
                    $"«{Path.GetFileName(path)}» está protegido.\nIntroduce la contraseña de apertura.");

                if (password is null)
                {
                    StatusText = "Apertura cancelada: el documento requiere contraseña.";
                    return;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PdfiumException)
            {
                StatusText = $"No se pudo abrir: {exception.Message}";
                return;
            }
            finally
            {
                IsBusy = false;
            }
        }

        StatusText = "No se pudo abrir: contraseña incorrecta.";
    }

    /// <summary>Se pide conservar el desplazamiento exacto de la vista tras una edición.</summary>
    public event Action? EditViewRestoreRequested;

    private void ReplaceSession(PdfDocumentSession session, bool resetView = false, bool keepTiles = false)
    {
        var previous = Session;
        Session = session;

        // Al editar, la lista de páginas se conserva y solo se cambia la sesión de cada una.
        // Recrearla obligaba al visor a levantar otra vez todas las páginas, y eso se veía
        // como un parpadeo y un salto de desplazamiento después de cada cambio.
        var mismoNumero = previous is not null && previous.PageCount == session.PageCount;

        if (mismoNumero && Pages.Count == session.PageCount)
        {
            foreach (var page in Pages)
            {
                page.Session = session;
            }
        }
        else
        {
            Pages.Clear();

            for (var index = 0; index < session.PageCount; index++)
            {
                Pages.Add(new PdfPageItem(session, index));
            }
        }

        CurrentPage = Math.Clamp(CurrentPage, 1, Math.Max(1, session.PageCount));
        previous?.Dispose(keepTiles);

        OnPropertyChanged(nameof(HasDocument));
        OnPropertyChanged(nameof(PageIndicator));
        OnPropertyChanged(nameof(DocumentName));

        // Solo al abrir un documento se vuelve al principio y se ajusta el ancho. Al editar,
        // la vista se queda donde estaba: si no, cada cambio parecía llevarte a la página 1.
        if (resetView)
        {
            ScrollToPageRequested?.Invoke(0);
            FitWidthRequested?.Invoke();
        }

        RefreshNotes();
    }

    /// <summary>Notas del documento, para dibujarlas como sobres en las páginas.</summary>
    public IReadOnlyList<PdfNoteMarker> Notes
    {
        get => _notes;
        private set
        {
            _notes = value;
            OnPropertyChanged();
        }
    }

    private IReadOnlyList<PdfNoteMarker> _notes = [];

    /// <summary>Vuelve a leer las notas del documento (tras abrir o después de cada cambio).</summary>
    public void RefreshNotes()
    {
        if (_content is null)
        {
            Notes = [];
            return;
        }

        try
        {
            var lista = new List<PdfNoteMarker>();
            var notas = PdfStamping.ListNotes(_content, _password);

            if (notas.Count == 0)
            {
                Notes = [];
                return;
            }

            // El alto se consulta una sola vez por página y el documento se abre una sola vez:
            // antes se abría por cada nota, y en un PDF con muchas notas eso tardaba segundos.
            using var documento = PdfiumDocument.Load(_content, _password);
            var altoPorPagina = new Dictionary<int, double>();

            foreach (var nota in notas)
            {
                if (!altoPorPagina.TryGetValue(nota.PageIndex, out var alto))
                {
                    if (nota.PageIndex < 0 || nota.PageIndex >= documento.PageCount)
                    {
                        continue;
                    }

                    using var hoja = documento.LoadPage(nota.PageIndex);
                    alto = hoja.Height;
                    altoPorPagina[nota.PageIndex] = alto;
                }

                lista.Add(new PdfNoteMarker(
                    nota.PageIndex,
                    nota.Index,
                    nota.Left,
                    alto - nota.Top,
                    nota.Right,
                    alto - nota.Bottom,
                    nota.Text));
            }

            Notes = lista;
            Traza($"notas leidas: {lista.Count}");
        }
        catch (Exception exception) when (exception is PdfiumException or InvalidOperationException)
        {
            Notes = [];
            Traza($"error leyendo notas: {exception.Message}");
            StatusText = $"No se pudieron leer las notas: {exception.Message}";
        }
    }

    /// <summary>Crea una nota en el punto donde se hizo clic. Devuelve su índice en la página.</summary>
    public async Task<int> AddNoteAtAsync(int pageIndex, double x, double y)
    {
        var alto = GetPageHeightPoints(pageIndex);
        if (alto <= 0)
        {
            return -1;
        }

        const double lado = 26;
        var rect = new AnnotationRect(x, alto - y - lado, x + lado, alto - y);
        var indice = -1;

        await ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var hoja = documento.LoadPage(pageIndex);
                indice = hoja.AnnotationCount;

                AnnotationBridge.Apply(
                    documento,
                    [
                        new Annotation
                        {
                            Page = pageIndex,
                            Kind = AnnotationKind.Note,
                            Rect = rect,
                            Contents = string.Empty,
                            Author = Environment.UserName,
                            Color = ColorFor(AnnotationKind.Note),
                        },
                    ]);

                return documento.SaveBytes();
            },
            "Nota creada. Escribe dentro y pulsa el disco para guardarla.",
            keepPage: pageIndex + 1, onlyPage: pageIndex).ConfigureAwait(true);

        Traza($"nota creada pagina={pageIndex} indice={indice}");
        return indice;
    }

    /// <summary>Guarda el texto escrito dentro de una nota.</summary>
    public Task UpdateNoteAsync(int pageIndex, int annotationIndex, string text)
        => ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);
                return pagina.UpdateAnnotationText(annotationIndex, text)
                    ? documento.SaveBytes()
                    : content;
            },
            "Nota guardada.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);

    /// <summary>Quita una nota entera.</summary>
    public Task RemoveNoteAsync(int pageIndex, int annotationIndex)
        => ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);
                return pagina.RemoveAnnotation(annotationIndex)
                    ? documento.SaveBytes()
                    : content;
            },
            "Nota quitada.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);

    private void UpdateTitle()
    {
        var mark = IsModified ? " •" : string.Empty;
        WindowTitle = $"{DocumentName}{mark} — πDF";
    }

    partial void OnIsModifiedChanged(bool value) => UpdateTitle();

    private double ComputeFitWidth(PdfDocumentSession session)
    {
        if (ViewportWidth <= 0 || session.PageCount == 0)
        {
            return 1.0;
        }

        var widest = 0d;
        foreach (var page in session.Pages)
        {
            widest = Math.Max(widest, page.Width);
        }

        return widest <= 0
            ? 1.0
            : Math.Clamp((ViewportWidth - 48) / widest, ZoomStops[0], ZoomStops[^1]);
    }

    [RelayCommand]
    public void FitWidth()
    {
        if (Session is not null)
        {
            _fitWidthMode = true;
            SetZoom(ComputeFitWidth(Session));
        }
    }

    [RelayCommand]
    private void ZoomIn()
    {
        _fitWidthMode = false;
        SetZoom(NextStop(Zoom, forward: true));
    }

    [RelayCommand]
    private void ZoomOut()
    {
        _fitWidthMode = false;
        SetZoom(NextStop(Zoom, forward: false));
    }

    [RelayCommand]
    private void ResetZoom()
    {
        _fitWidthMode = false;
        SetZoom(1.0);
    }

    public void SetZoom(double value)
        => Zoom = Math.Clamp(value, ZoomStops[0], ZoomStops[^1]);

    public void StepZoom(bool forward)
    {
        _fitWidthMode = false;
        SetZoom(NextStop(Zoom, forward));
    }

    /// <summary>Si el usuario está en "ajustar ancho", el zoom sigue al tamaño de la ventana.</summary>
    public void OnViewportResized()
    {
        if (_fitWidthMode && Session is not null)
        {
            SetZoom(ComputeFitWidth(Session));
        }
    }

    private static double NextStop(double current, bool forward)
    {
        if (forward)
        {
            foreach (var stop in ZoomStops)
            {
                if (stop > current + 0.001)
                {
                    return stop;
                }
            }

            return ZoomStops[^1];
        }

        for (var index = ZoomStops.Length - 1; index >= 0; index--)
        {
            if (ZoomStops[index] < current - 0.001)
            {
                return ZoomStops[index];
            }
        }

        return ZoomStops[0];
    }

    [RelayCommand]
    private void GoToPage()
    {
        if (Session is null || Session.PageCount == 0)
        {
            return;
        }

        var target = Math.Clamp(CurrentPage, 1, Session.PageCount);
        CurrentPage = target;
        ScrollToPageRequested?.Invoke(target - 1);
    }

    /// <summary>Va a la página indicada (0-based). Lo usan las miniaturas.</summary>
    public void SelectPage(int index)
    {
        if (Session is null || Session.PageCount == 0)
        {
            return;
        }

        var target = Math.Clamp(index + 1, 1, Session.PageCount);
        CurrentPage = target;
        ScrollToPageRequested?.Invoke(target - 1);
    }

    [RelayCommand]
    private void ToggleThumbnails() => IsThumbnailsVisible = !IsThumbnailsVisible;

    /// <summary>Página anterior, sin salirse del documento.</summary>
    [RelayCommand]
    private void PreviousPage()
    {
        if (CurrentPage > 1)
        {
            CurrentPage--;
        }
    }

    /// <summary>Página siguiente, sin salirse del documento.</summary>
    [RelayCommand]
    private void NextPage()
    {
        var total = Session?.PageCount ?? 0;
        if (total > 0 && CurrentPage < total)
        {
            CurrentPage++;
        }
    }

    public void SetCurrentPageFromScroll(int index)
    {
        if (Session is null || index < 0 || index >= Session.PageCount)
        {
            return;
        }

        CurrentPage = index + 1;
    }

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomText));

    partial void OnCurrentPageChanged(int value)
    {
        if (Session is not null)
        {
            CurrentPage = Math.Clamp(value, 1, Session.PageCount);
        }
    }

    // --- Edición de páginas -----------------------------------------------------

    [RelayCommand]
    private Task RotateLeft() => ApplyEditAsync(
        content => PdfPageOperations.Rotate(content, CurrentPage - 1, -1, _password),
        "Página girada a la izquierda.");

    /// <summary>Alto de una página en puntos PDF (para pasar de pantalla a coordenadas del PDF).</summary>
    public double GetPageHeightPoints(int pageIndex)
        => Session is not null && pageIndex >= 0 && pageIndex < Session.PageCount
            ? Session.Pages[pageIndex].Height
            : 0;

    /// <summary>Mueve el objeto de contenido indicado (desplazamiento en puntos, Y hacia abajo).</summary>
    public Task MoveObjectAsync(int pageIndex, int objectIndex, double offsetX, double offsetY)
        => ApplyEditAsync(
            content => PdfStamping.MoveObject(content, pageIndex, objectIndex, offsetX, offsetY, _password),
            $"Objeto movido en la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);

    /// <summary>Quita el objeto de contenido indicado.</summary>
    public Task RemoveObjectAsync(int pageIndex, int objectIndex)
        => ApplyEditAsync(
            content => PdfStamping.RemoveObject(content, pageIndex, objectIndex, _password),
            $"Objeto quitado de la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);

    /// <summary>
    /// Edita el texto que hay bajo un punto: se tapa la palabra y se escribe la nueva con
    /// el mismo tamaño. El PDF no guarda «palabras», así que se sustituye por encima.
    /// </summary>
    public async Task ReplaceTextAtAsync(int pageIndex, double x, double y)
    {
        if (Session is not { } session)
        {
            return;
        }

        PdfTextLayout layout;
        try
        {
            layout = await session.GetTextLayoutAsync(pageIndex).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo leer el texto: {exception.Message}";
            return;
        }

        var indice = layout.IndexAt(x, y);
        if (indice < 0)
        {
            StatusText = "Ahí no hay texto. Usa «Insertar → Texto» para escribir uno nuevo.";
            return;
        }

        // La línea completa es lo que se espera al decir «editar este texto».
        var rango = layout.LineAt(indice);
        if (rango.Length <= 0)
        {
            rango = layout.WordAt(indice);
        }

        if (rango.Length <= 0)
        {
            StatusText = "Ahí no hay texto que reemplazar.";
            return;
        }

        var linea = layout.GetText(rango.Start, rango.Length).Trim();
        var palabra = layout.GetText(layout.WordAt(indice).Start, layout.WordAt(indice).Length).Trim();

        // Se edita el objeto de texto que hay bajo el cursor: así se conservan la fuente, el
        // tamaño y la posición, y el texto original desaparece de verdad (no se tapa).
        var encontrado = HitTestObject(pageIndex, x, y);
        var textoDelObjeto = encontrado.Kind == PdfStamping.HitKind.Content
            ? Session?.GetObjectText(pageIndex, encontrado.Index)
            : null;

        if (string.IsNullOrEmpty(textoDelObjeto))
        {
            StatusText = "Ese texto no está en un objeto editable (puede venir dentro de una imagen). Usa «Insertar → Texto» para escribirlo encima.";
            return;
        }

        var buscado = textoDelObjeto.Contains(linea, StringComparison.Ordinal)
            ? linea
            : palabra;

        if (!textoDelObjeto.Contains(buscado, StringComparison.Ordinal) || buscado.Length == 0)
        {
            StatusText = "No se pudo localizar ese texto dentro del objeto. Prueba con la palabra exacta.";
            return;
        }

        var dialogo = new TextPromptDialog(
            "Editar el texto",
            $"Ahora dice «{buscado}». Escribe cómo debe quedar:",
            buscado)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialogo.ShowDialog() != true || dialogo.Text.Length == 0 || dialogo.Text == buscado)
        {
            return;
        }

        var reemplazo = dialogo.Text;
        var objeto = encontrado.Index;

        await ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);

                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);

                return PdfPageContent.ReplaceTextInObject(pagina, objeto, buscado, reemplazo)
                    ? documento.SaveBytes()
                    : content;
            },
            $"Texto cambiado por «{reemplazo}» en su sitio. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>Datos de lo que hay en un punto, para la mano y el menú del botón derecho.</summary>
    public PdfStamping.PageHit HitTestObject(int pageIndex, double x, double y)
        => Session is { } session ? session.FindHit(pageIndex, x, y) : default;

    /// <summary>Quita lo que haya en un punto: contenido o anotación.</summary>
    public Task RemoveObjectAtAsync(int pageIndex, double x, double y)
        => ApplyEditAsync(
            content => PdfStamping.RemoveHit(content, pageIndex, x, y, _password),
            $"Quitado lo que había en la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);

    /// <summary>Mueve lo que haya en un punto el desplazamiento indicado.</summary>
    public Task MoveHitAsync(int pageIndex, double x, double y, double offsetX, double offsetY)
    {
        var encontrado = HitTestObject(pageIndex, x, y);
        Traza($"MoveHitAsync pagina={pageIndex} x={x:0.##} y={y:0.##} dx={offsetX:0.##} dy={offsetY:0.##} tipo={encontrado.Kind}");

        if (encontrado.Kind == PdfStamping.HitKind.None)
        {
            StatusText = "Ahí no hay nada que mover: la mano agarra justo lo que esté debajo del puntero.";
            return Task.CompletedTask;
        }

        return ApplyEditAsync(
            content =>
            {
                var resultado = PdfStamping.MoveHit(content, pageIndex, x, y, offsetX, offsetY, _password);
                Traza($"  contenido antes={content.Length} despues={resultado.Length} mismo={(ReferenceEquals(resultado, content))}");
                return resultado;
            },
            $"Objeto movido en la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>Pone el objeto de un punto delante o detrás del resto de la página.</summary>
    public Task ReorderObjectAsync(int pageIndex, double x, double y, bool alFrente)
    {
        var encontrado = HitTestObject(pageIndex, x, y);
        if (encontrado.Kind != PdfStamping.HitKind.Content)
        {
            StatusText = "Ahí no hay un objeto de la página (una imagen, un texto o una forma).";
            return Task.CompletedTask;
        }

        var objeto = encontrado.Index;

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);
                return PdfPageContent.ReorderObject(pagina, objeto, alFrente)
                    ? documento.SaveBytes()
                    : content;
            },
            alFrente
                ? $"Objeto traído al frente en la página {pageIndex + 1}."
                : $"Objeto enviado al fondo en la página {pageIndex + 1}.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>
    /// Recorta el objeto de un punto a la zona marcada: se queda solo el trozo que cae dentro.
    /// El resultado se dibuja como imagen, así que el recorte es exactamente lo que se ve.
    /// </summary>
    public Task CropObjectToAreaAsync(int pageIndex, double x, double y)
    {
        var encontrado = HitTestObject(pageIndex, x, y);
        var zona = PendingArea ?? PendingCrop;

        if (encontrado.Kind != PdfStamping.HitKind.Content || zona is null || _content is null)
        {
            StatusText = "Marca primero una zona con «Marcar zona» y pulsa encima de la imagen.";
            return Task.CompletedTask;
        }

        if (zona.PageIndex != pageIndex)
        {
            StatusText = "La zona marcada está en otra página.";
            return Task.CompletedTask;
        }

        var session = Session;
        if (session is null)
        {
            return Task.CompletedTask;
        }

        var alto = session.Pages[pageIndex].Height;

        // La caja del objeto viene del PDF (cero abajo); la zona, de la pantalla (cero arriba).
        var izquierda = Math.Max(zona.Rect.X, encontrado.Left);
        var derecha = Math.Min(zona.Rect.X + zona.Rect.Width, encontrado.Right);
        var arriba = Math.Max(zona.Rect.Y, alto - encontrado.Top);
        var abajo = Math.Min(zona.Rect.Y + zona.Rect.Height, alto - encontrado.Bottom);

        if (derecha - izquierda < 4 || abajo - arriba < 4)
        {
            StatusText = "La zona marcada no se cruza con la imagen. Marca una parte de la imagen.";
            return Task.CompletedTask;
        }

        var recorte = new PdfRect(izquierda, arriba, derecha - izquierda, abajo - arriba);
        var objeto = encontrado.Index;
        var izquierdaPdf = izquierda;
        var abajoPdf = alto - abajo;
        var anchoPdf = derecha - izquierda;
        var altoPdf = abajo - arriba;

        var png = RenderAreaPng(new CropSelection(pageIndex, recorte));

        ClearArea();
        ClearCrop();

        return ApplyEditAsync(
            content =>
            {
                byte[] sinOriginal;
                using (var documento = PdfiumDocument.Load(content, _password))
                {
                    using var pagina = documento.LoadPage(pageIndex);
                    if (!PdfPageContent.RemoveObject(pagina, objeto))
                    {
                        return content;
                    }

                    sinOriginal = documento.SaveBytes();
                }

                return PdfImageStamper.AddImage(
                    sinOriginal,
                    pageIndex,
                    png,
                    izquierdaPdf,
                    abajoPdf,
                    anchoPdf,
                    altoPdf,
                    _password);
            },
            $"Imagen recortada a la zona marcada en la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>Estira el objeto seleccionado con los factores indicados (los de las esquinas).</summary>
    public Task ScaleObjectAtAsync(int pageIndex, double x, double y, double factorX, double factorY)    {
        if (factorX <= 0 || factorY <= 0 || (Math.Abs(factorX - 1) < 0.005 && Math.Abs(factorY - 1) < 0.005))
        {
            return Task.CompletedTask;
        }

        var encontrado = HitTestObject(pageIndex, x, y);
        if (encontrado.Kind == PdfStamping.HitKind.None)
        {
            return Task.CompletedTask;
        }

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);

                var aplicado = encontrado.Kind == PdfStamping.HitKind.Content
                    ? PdfPageContent.ScaleObject(pagina, encontrado.Index, factorX, factorY)
                    : false;

                return aplicado ? documento.SaveBytes() : content;
            },
            $"Tamaño cambiado en la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>Pide un tamaño nuevo para el objeto de un punto y lo aplica.</summary>
    public async Task ResizeObjectAsync(int pageIndex, double x, double y)    {
        var encontrado = HitTestObject(pageIndex, x, y);

        if (encontrado.Kind != PdfStamping.HitKind.Content)
        {
            StatusText = "Ahí no hay una imagen ni un objeto al que cambiar el tamaño.";
            return;
        }

        var ancho = encontrado.Right - encontrado.Left;
        var alto = encontrado.Top - encontrado.Bottom;

        if (ancho <= 0.5 || alto <= 0.5)
        {
            StatusText = "Ese objeto es demasiado pequeño para cambiarle el tamaño.";
            return;
        }

        var dialogo = new ObjectSizeDialog(ancho, alto)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialogo.ShowDialog() != true)
        {
            return;
        }

        var factorX = dialogo.NuevoAncho / ancho;
        var factorY = dialogo.NuevoAlto / alto;
        var objeto = encontrado.Index;

        await ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);
                return PdfPageContent.ScaleObject(pagina, objeto, factorX, factorY)
                    ? documento.SaveBytes()
                    : content;
            },
            $"Tamaño cambiado en la página {pageIndex + 1}.").ConfigureAwait(true);
    }

    /// <summary>
    /// Resalta, subraya o tacha exactamente el texto seleccionado: una marca por cada línea
    /// que ocupa la selección, igual que en Word.
    /// </summary>
    public Task MarkTextAsync(int pageIndex, IReadOnlyList<PdfTextBox> boxes)
    {
        if (CurrentAnnotationKind is not { } kind
            || kind is not (AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut)
            || boxes.Count == 0)
        {
            return Task.CompletedTask;
        }

        var marca = kind switch
        {
            AnnotationKind.Highlight => PdfStamping.PageMark.Highlight,
            AnnotationKind.Underline => PdfStamping.PageMark.Underline,
            _ => PdfStamping.PageMark.StrikeOut,
        };

        var color = kind == AnnotationKind.Highlight ? HighlightColor : MarkColor;
        var (rojo, verde, azul) = ParseColor(color, kind);
        var grosor = kind == AnnotationKind.Highlight ? 1 : MarkStrokeWidth;

        var areas = new List<(double Left, double Top, double Right, double Bottom)>(boxes.Count);

        foreach (var box in boxes)
        {
            // El marcador engorda hacia arriba, como cuando se pasa el rotulador por encima.
            var top = kind == AnnotationKind.Highlight && HighlightWidth > 1.01
                ? box.Top - ((box.Bottom - box.Top) * (HighlightWidth - 1))
                : box.Top;

            areas.Add((box.Left, top, box.Right, box.Bottom));
        }

        return ApplyEditAsync(
            content =>
            {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var resultado = PdfStamping.MarkMany(content, pageIndex, areas, marca, rojo, verde, azul, grosor, _password);

            var izquierda = areas.Min(a => Math.Min(a.Left, a.Right));
            var derecha = areas.Max(a => Math.Max(a.Left, a.Right));
            var arriba = areas.Min(a => Math.Min(a.Top, a.Bottom));
            var abajo = areas.Max(a => Math.Max(a.Top, a.Bottom));

            Traza($"marca {marca} pag={pageIndex} cajas={areas.Count} zona=({izquierda:0.#},{arriba:0.#})-({derecha:0.#},{abajo:0.#}) {content.Length}->{resultado.Length} bytes en {reloj.ElapsedMilliseconds} ms");
            return resultado;
            },
            $"{DescribirMarca(kind)} aplicado al texto de la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1,
            onlyPage: pageIndex);
    }

    /// <summary>Traza de diagnóstico del movimiento, en el mismo archivo que usa el visor.</summary>
    private static void Traza(string mensaje)
        => PiDF.App.Services.AppLog.Write("mano.log", $"vm {mensaje}");

    /// <summary>Anotación que hay en un punto (para leer o quitar una nota).</summary>
    public PdfAnnotData? FindAnnotationAt(int pageIndex, double x, double y)
        => Session is { } session ? session.FindAnnotationAt(pageIndex, x, y) : null;

    /// <summary>Quita la anotación que hay en un punto de la página.</summary>
    public Task RemoveAnnotationAtAsync(int pageIndex, double x, double y)
        => ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);

                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);
                return pagina.RemoveAnnotationAt(x, y) ? documento.SaveBytes() : content;
            },
            $"Nota quitada de la página {pageIndex + 1}. Guarda para conservarlo.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);


    [RelayCommand]
    private void StartLink()
    {
        var dialog = new TextPromptDialog(
            "Poner un enlace",
            "Dirección que se abrirá al pulsar esa zona (por ejemplo https://pidf.app)")
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.Text))
        {
            return;
        }

        PendingLinkUri = dialog.Text;
        IsLinkMode = true;
    }

    private async Task AddLinkAsync(int pageIndex, PdfRect area)
    {
        var content = _content;
        var uri = PendingLinkUri;
        PendingLinkUri = string.Empty;

        if (content is null || string.IsNullOrWhiteSpace(uri))
        {
            return;
        }

        var alto = GetPageHeightPoints(pageIndex);
        if (alto <= 0)
        {
            return;
        }

        try
        {
            // El arrastre se mide desde arriba; el enlace va en coordenadas del PDF.
            await ApplyEditAsync(
                actual => PdfLinkBuilder.AddUriLink(
                    actual,
                    pageIndex,
                    area.X,
                    alto - area.Bottom,
                    area.Right,
                    alto - area.Y,
                    uri,
                    _password),
                $"Enlace añadido: {uri}",
                keepPage: CurrentPage, onlyPage: pageIndex);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo poner el enlace: {exception.Message}";
        }
    }

    // --- Herramientas de anotación --------------------------------------------

    [ObservableProperty]
    private bool _isAnnotationHighlight;

    [ObservableProperty]
    private bool _isAnnotationBox;

    [ObservableProperty]
    private bool _isAnnotationNote;

    [ObservableProperty]
    private bool _isAnnotationUnderline;

    [ObservableProperty]
    private bool _isAnnotationStrike;

    [ObservableProperty]
    private bool _isAnnotationInk;

    [ObservableProperty]
    private bool _isAnnotationArrow;

    /// <summary>Color del resaltado (cualquier valor <c>#RRGGBB</c>).</summary>
    [ObservableProperty]
    private string _highlightColor = "#FFD400";

    /// <summary>Color del recuadro, el subrayado y el tachado.</summary>
    [ObservableProperty]
    private string _markColor = "#E53935";

    /// <summary>Grosor del trazo del recuadro, el subrayado y el tachado, en puntos.</summary>
    [ObservableProperty]
    private double _markStrokeWidth = 1.5;

    /// <summary>Color de la pluma al dibujar a mano.</summary>
    [ObservableProperty]
    private string _inkColor = "#111111";

    /// <summary>Grosor de la pluma al dibujar a mano, en puntos.</summary>
    [ObservableProperty]
    private double _inkWidth = 2;

    /// <summary>Cuánto engorda el marcador respecto a la zona marcada (1 = igual).</summary>
    [ObservableProperty]
    private double _highlightWidth = 1;

    /// <summary>Herramienta activa para la vista, o vacío si no hay ninguna.</summary>
    public string AnnotationTool => CurrentAnnotationKind?.ToString() ?? string.Empty;

    /// <summary>Tipo de anotación activo, o <c>null</c> si no hay ninguno.</summary>
    public AnnotationKind? CurrentAnnotationKind => IsAnnotationHighlight
        ? AnnotationKind.Highlight
        : IsAnnotationBox
            ? AnnotationKind.Square
            : IsAnnotationNote
                ? AnnotationKind.Note
                : IsAnnotationUnderline
                    ? AnnotationKind.Underline
                    : IsAnnotationStrike
                        ? AnnotationKind.StrikeOut
                        : IsAnnotationInk
                            ? AnnotationKind.Ink
                            : IsAnnotationArrow
                                ? AnnotationKind.Arrow
                                : null;

    /// <summary>Apaga todas las herramientas (después de dibujar una anotación).</summary>
    public void ClearAnnotationTool()
    {
        IsAnnotationHighlight = false;
        IsAnnotationBox = false;
        IsAnnotationNote = false;
        IsAnnotationUnderline = false;
        IsAnnotationStrike = false;
        IsAnnotationInk = false;
        IsAnnotationArrow = false;
    }

    partial void OnIsAnnotationHighlightChanged(bool value) => ActualizarHerramienta(AnnotationKind.Highlight, value);

    partial void OnIsAnnotationBoxChanged(bool value) => ActualizarHerramienta(AnnotationKind.Square, value);

    partial void OnIsAnnotationNoteChanged(bool value) => ActualizarHerramienta(AnnotationKind.Note, value);

    partial void OnIsAnnotationUnderlineChanged(bool value) => ActualizarHerramienta(AnnotationKind.Underline, value);

    partial void OnIsAnnotationStrikeChanged(bool value) => ActualizarHerramienta(AnnotationKind.StrikeOut, value);

    partial void OnIsAnnotationInkChanged(bool value) => ActualizarHerramienta(AnnotationKind.Ink, value);

    partial void OnIsAnnotationArrowChanged(bool value) => ActualizarHerramienta(AnnotationKind.Arrow, value);

    /// <summary>Solo puede haber una herramienta activa a la vez.</summary>
    private void ActualizarHerramienta(AnnotationKind activa, bool encendida)
    {
        if (encendida)
        {
            // Dibujar y mover con la mano no pueden estar a la vez: el mismo arrastre sirve
            // para las dos cosas y se estorban.
            IsHandMode = false;
            IsImageMoveMode = false;
            IsTextMode = false;
            IsCoverMode = false;
            IsSelectionMode = false;
            IsAreaSelectMode = false;
            IsFieldMode = false;
            IsSignatureMode = false;
            IsRedactionMode = false;
            IsLinkMode = false;

            IsAnnotationHighlight = activa == AnnotationKind.Highlight;
            IsAnnotationBox = activa == AnnotationKind.Square;
            IsAnnotationNote = activa == AnnotationKind.Note;
            IsAnnotationUnderline = activa == AnnotationKind.Underline;
            IsAnnotationStrike = activa == AnnotationKind.StrikeOut;
            IsAnnotationInk = activa == AnnotationKind.Ink;
            IsAnnotationArrow = activa == AnnotationKind.Arrow;
        }

        NotifyAnnotationTool();
    }

    private void NotifyAnnotationTool()
    {
        OnPropertyChanged(nameof(AnnotationTool));
        OnPropertyChanged(nameof(CurrentAnnotationKind));
        OnPropertyChanged(nameof(GrosorDeHerramienta));
    }

    /// <summary>Abre el selector de color de la herramienta que esté activa.</summary>
    [RelayCommand]
    public void ElegirColorDeHerramienta()
    {
        var (actual, nombre) = CurrentAnnotationKind switch
        {
            AnnotationKind.Ink => (InkColor, "la pluma"),
            AnnotationKind.Highlight => (HighlightColor, "el marcador"),
            _ => (MarkColor, "el trazo"),
        };

        var dialogo = new ColorPickerDialog(actual, nombre)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialogo.ShowDialog() != true)
        {
            return;
        }

        if (IsAnnotationInk)
        {
            InkColor = dialogo.Color;
        }
        else if (IsAnnotationHighlight)
        {
            HighlightColor = dialogo.Color;
        }
        else
        {
            MarkColor = dialogo.Color;
        }

        StatusText = $"Color de {nombre}: {dialogo.Color}.";
    }

    /// <summary>Grosor de la herramienta activa, en puntos (en el marcador, cuánto engorda).</summary>
    public double GrosorDeHerramienta
    {
        get => IsAnnotationInk ? InkWidth : IsAnnotationHighlight ? HighlightWidth : MarkStrokeWidth;
        set
        {
            var acotado = Math.Clamp(value, 0.5, 8);

            if (IsAnnotationInk)
            {
                InkWidth = acotado;
            }
            else if (IsAnnotationHighlight)
            {
                HighlightWidth = acotado;
            }
            else
            {
                MarkStrokeWidth = acotado;
            }
        }
    }

    /// <summary>Cambia el grosor de la herramienta activa.</summary>
    public void CambiarGrosorDeHerramienta(double grosor)
    {
        GrosorDeHerramienta = grosor;
        StatusText = $"Grosor del trazo: {grosor} pt.";
    }

    partial void OnInkWidthChanged(double value) => OnPropertyChanged(nameof(GrosorDeHerramienta));

    partial void OnHighlightWidthChanged(double value) => OnPropertyChanged(nameof(GrosorDeHerramienta));

    partial void OnMarkStrokeWidthChanged(double value) => OnPropertyChanged(nameof(GrosorDeHerramienta));

    /// <summary>Añade una anotación a la página indicada (0-based) y marca el documento.</summary>
    public Task AddAnnotationAsync(int pageIndex, AnnotationKind kind, AnnotationRect rect, string? contents)
    {
        // Las marcas (resaltar, subrayar, tachar y recuadro) se pintan dentro del contenido:
        // así se ven siempre, porque PDFium no genera la apariencia de esas anotaciones.
        if (kind is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut or AnnotationKind.Square)
        {
            var alto = GetPageHeightPoints(pageIndex);
            if (alto <= 0)
            {
                return Task.CompletedTask;
            }

            var marca = kind switch
            {
                AnnotationKind.Highlight => PdfStamping.PageMark.Highlight,
                AnnotationKind.Square => PdfStamping.PageMark.Box,
                AnnotationKind.Underline => PdfStamping.PageMark.Underline,
                _ => PdfStamping.PageMark.StrikeOut,
            };

            var color = kind == AnnotationKind.Highlight ? HighlightColor : MarkColor;
            var (rojo, verde, azul) = ParseColor(color, kind);

            // El marcador engorda hacia arriba, como cuando se pasa el rotulador por encima.
            if (kind == AnnotationKind.Highlight && HighlightWidth > 1.01)
            {
                var extra = (rect.Top - rect.Bottom) * (HighlightWidth - 1);
                rect = new AnnotationRect(rect.Left, rect.Bottom, rect.Right, rect.Top + extra);
            }

            var area = new EditArea(
                pageIndex,
                rect.Left,
                alto - rect.Top,
                rect.Right,
                alto - rect.Bottom);

            return ApplyEditAsync(
                content => PdfStamping.Mark(
                    content,
                    area,
                    marca,
                    rojo,
                    verde,
                    azul,
                    kind == AnnotationKind.Highlight ? 1 : MarkStrokeWidth,
                    _password),
                $"{DescribirMarca(kind)} en la página {pageIndex + 1}. Guarda para conservarla.",
                keepPage: pageIndex + 1, onlyPage: pageIndex);
        }

        // El autor va en /T y, en las notas, también en el texto: así se ve al abrir el
        // comentario en cualquier lector, sin depender de que muestre el panel de anotaciones.
        var author = Environment.UserName;
        var text = kind == AnnotationKind.Note && !string.IsNullOrWhiteSpace(contents)
            ? $"{author} · {DateTime.Now:g}{Environment.NewLine}{contents}"
            : contents;

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                AnnotationBridge.Apply(
                    documento,
                    [
                        new Annotation
                        {
                            Page = pageIndex,
                            Kind = kind,
                            Rect = rect,
                            Contents = text,
                            Author = author,
                            Color = ColorFor(kind),
                        },
                    ]);

                return documento.SaveBytes();
            },
            $"{(kind == AnnotationKind.Note ? "Nota" : "Anotación")} añadida en la página {pageIndex + 1}. Guarda para conservarla.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    private static string DescribirMarca(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Highlight => "Resaltado",
        AnnotationKind.Square => "Recuadro",
        AnnotationKind.Underline => "Subrayado",
        _ => "Tachado",
    };

    /// <summary>Color de la marca en curso; si no se entiende, el de siempre para ese tipo.</summary>
    private static (byte Red, byte Green, byte Blue) ParseColor(string? color, AnnotationKind kind)
    {
        var texto = string.IsNullOrWhiteSpace(color) ? ColorFor(kind) : color.Trim();

        if (texto.StartsWith('#') && texto.Length == 7
            && byte.TryParse(texto.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out var rojo)
            && byte.TryParse(texto.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out var verde)
            && byte.TryParse(texto.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out var azul))
        {
            return (rojo, verde, azul);
        }

        return (229, 57, 53);
    }

    /// <summary>
    /// Añade un trazo (lápiz) o una flecha. Los puntos llegan en coordenadas del PDF
    /// (origen abajo a la izquierda), como el resto de anotaciones.
    /// </summary>
    public Task AddStrokeAnnotationAsync(int pageIndex, AnnotationKind kind, IReadOnlyList<AnnotationPoint> points)
    {
        if (points.Count < 2 || kind is not (AnnotationKind.Ink or AnnotationKind.Arrow))
        {
            Traza($"trazo ignorado kind={kind} puntos={points.Count}");
            return Task.CompletedTask;
        }

        // La flecha es una anotación Line, y las anotaciones Line no se ven porque el motor no
        // les genera apariencia: se pinta dentro del contenido, como las marcas.
        if (kind == AnnotationKind.Arrow)
        {
            var (rojo, verde, azul) = AnnotationBridge.DescomponerColor(InkColor);
            var grosor = Math.Clamp(InkWidth, 0.5, 8);
            var inicio = points[0];
            var fin = points[^1];

            Traza($"flecha {inicio.X:0},{inicio.Y:0} -> {fin.X:0},{fin.Y:0} color={InkColor} grosor={grosor}");

            return ApplyEditAsync(
                content =>
                {
                    var resultado = PdfStamping.Arrow(
                        content,
                        pageIndex,
                        inicio.X,
                        inicio.Y,
                        fin.X,
                        fin.Y,
                        rojo,
                        verde,
                        azul,
                        grosor,
                        _password);

                    Traza($"flecha pintada {content.Length} -> {resultado.Length}");
                    return resultado;
                },
                $"Flecha añadida en la página {pageIndex + 1}. Guarda para conservarla.",
                keepPage: pageIndex + 1, onlyPage: pageIndex);
        }

        var izquierda = points.Min(p => p.X);
        var derecha = points.Max(p => p.X);
        var abajo = points.Min(p => p.Y);
        var arriba = points.Max(p => p.Y);

        // Un trazo recto tendría grosor cero y el visor no lo dibujaría: se le da
        // un mínimo de un punto en cada eje.
        var rect = new AnnotationRect(
            izquierda,
            abajo,
            Math.Max(derecha, izquierda + 1),
            Math.Max(arriba, abajo + 1));

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                AnnotationBridge.Apply(
                    documento,
                    [
                        new Annotation
                        {
                            Page = pageIndex,
                            Kind = kind,
                            Rect = rect,
                            Points = points,
                            Color = ColorFor(kind),
                        },
                    ]);

                return documento.SaveBytes();
            },
            $"{(kind == AnnotationKind.Arrow ? "Flecha" : "Trazo")} añadida en la página {pageIndex + 1}. Guarda para conservarla.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    private static string ColorFor(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Highlight => "#FFD400",
        AnnotationKind.Underline => "#1976D2",
        AnnotationKind.StrikeOut => "#E53935",
        AnnotationKind.Ink => "#C2185B",
        AnnotationKind.Arrow => "#C2185B",
        AnnotationKind.Note => "#FFB300",
        _ => "#E53935",
    };

    [RelayCommand]
    private Task RotateRight() => ApplyEditAsync(
        content => PdfPageOperations.Rotate(content, CurrentPage - 1, 1, _password),
        "Página girada a la derecha.");

    /// <summary>
    /// Guarda todas las anotaciones del documento en un archivo XFDF, que entienden Adobe,
    /// Foxit y otros lectores.
    /// </summary>
    [RelayCommand]
    private Task ExportAnnotations()
    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            using var documento = PdfiumDocument.Load(content, _password);
            var anotaciones = AnnotationBridge.Read(documento);

            if (anotaciones.Count == 0)
            {
                StatusText = "Este documento no tiene anotaciones que exportar.";
                return Task.CompletedTask;
            }

            var dialog = new SaveFileDialog
            {
                Title = "Guardar las anotaciones",
                Filter = "Anotaciones XFDF (*.xfdf)|*.xfdf",
                FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-anotaciones.xfdf",
                AddExtension = true,
                DefaultExt = ".xfdf",
            };

            if (dialog.ShowDialog() != true)
            {
                return Task.CompletedTask;
            }

            Xfdf.Save(dialog.FileName, anotaciones);
            StatusText = $"{anotaciones.Count} anotaciones guardadas en {Path.GetFileName(dialog.FileName)}.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudieron exportar las anotaciones: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    /// <summary>Añade al documento las anotaciones de un archivo XFDF.</summary>
    [RelayCommand]
    private Task ImportAnnotations()
    {
        if (_content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Importar anotaciones",
            Filter = "Anotaciones XFDF (*.xfdf)|*.xfdf|Todos los archivos (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        IReadOnlyList<Annotation> anotaciones;
        try
        {
            anotaciones = Xfdf.Load(dialog.FileName);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or System.Xml.XmlException)
        {
            StatusText = $"No se pudo leer el archivo XFDF: {exception.Message}";
            return Task.CompletedTask;
        }

        if (anotaciones.Count == 0)
        {
            StatusText = "El archivo XFDF no tiene anotaciones.";
            return Task.CompletedTask;
        }

        var pageCount = Session?.PageCount ?? 1;
        var validas = anotaciones.Where(a => a.Page >= 0 && a.Page < pageCount).ToArray();
        if (validas.Length == 0)
        {
            StatusText = "Las anotaciones del archivo apuntan a páginas que este documento no tiene.";
            return Task.CompletedTask;
        }

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                AnnotationBridge.Apply(documento, validas);
                return documento.SaveBytes();
            },
            $"{validas.Length} anotaciones importadas. Guarda para conservarlas.");
    }

    /// <summary>
    /// Inserta una imagen (logo, sello o firma escaneada) en el centro de la página actual.
    /// Lo hace PDFsharp porque PDFium no escribe objetos imagen al guardar.
    /// </summary>
    [RelayCommand]
    private Task InsertImage()
    {
        var session = Session;
        if (session is null || _content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Insertar una imagen en la página",
            Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos los archivos (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        byte[] image;
        try
        {
            image = File.ReadAllBytes(dialog.FileName);
        }
        catch (IOException exception)
        {
            StatusText = $"No se pudo leer la imagen: {exception.Message}";
            return Task.CompletedTask;
        }

        var pageIndex = CurrentPage - 1;
        var page = session.Pages[pageIndex];

        try
        {
            // La imagen ocupa como mucho un tercio del ancho, sin deformarse.
            var (pixelWidth, pixelHeight) = PdfImageStamper.MeasureImage(image);
            var maxWidth = page.Width / 3;
            var ratio = pixelHeight > 0 ? pixelWidth / pixelHeight : 1;

            var width = Math.Min(maxWidth, page.Width * 0.9);
            var height = width / Math.Max(0.01, ratio);

            if (height > page.Height * 0.9)
            {
                height = page.Height * 0.9;
                width = height * ratio;
            }

            var left = (page.Width - width) / 2;
            var bottom = (page.Height - height) / 2;

            var fileName = Path.GetFileName(dialog.FileName);

            return ApplyEditAsync(
                content => PdfImageStamper.AddImage(
                    content, pageIndex, image, left, bottom, width, height, _password),
                $"Imagen «{fileName}» insertada en la página {CurrentPage}.");
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            StatusText = $"No se pudo insertar la imagen: {exception.Message}";
            return Task.CompletedTask;
        }
    }

    /// <summary>Cifra el documento con contraseña de apertura y permisos (AES-256).</summary>
    [RelayCommand]
    private async Task ProtectDocument()
    {
        if (_content is null)
        {
            return;
        }

        var dialog = new ProtectDialog
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var permissions = dialog.Permissions;
        var userPassword = dialog.UserPassword;
        var ownerPassword = dialog.OwnerPassword;

        await ApplyEditAsync(
            content => PdfProtector.Protect(content, userPassword, ownerPassword, permissions, _password),
            "Documento protegido con AES-256. Guarda para conservar la contraseña.");

        // El documento ya está cifrado en memoria: a partir de ahora hace falta la clave.
        _password ??= userPassword;
    }

    /// <summary>Muestra los datos del documento: tamaño, metadatos y contenido de la página.</summary>
    [RelayCommand]
    private Task ShowProperties()
    {
        var content = _content;
        var session = Session;
        if (content is null || session is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            using var documento = PdfiumDocument.Load(content, _password);
            var metas = documento.GetMetadata();

            var pageIndex = CurrentPage - 1;
            using var pagina = documento.LoadPage(pageIndex);

            var tamano = $"{pagina.Width:0.#} × {pagina.Height:0.#} pt " +
                $"({PropertiesWindow.PointsToMillimetres(pagina.Width)} × {PropertiesWindow.PointsToMillimetres(pagina.Height)})";

            var filas = new List<(string Label, string Value)>
            {
                ("Páginas", documento.PageCount.ToString(CultureInfo.CurrentCulture)),
                ("Página actual", $"{CurrentPage} de {session.PageCount}"),
                ("Tamaño de esta página", tamano),
                ("Rotación", $"{pagina.Rotation * 90}°"),
                ("Anotaciones en esta página", pagina.AnnotationCount.ToString(CultureInfo.CurrentCulture)),
                ("Objetos de contenido", PdfPageContent.CountObjects(pagina).ToString(CultureInfo.CurrentCulture)),
                ("Título", metas["Title"]),
                ("Autor", metas["Author"]),
                ("Asunto", metas["Subject"]),
                ("Palabras clave", metas["Keywords"]),
                ("Creado con", metas["Creator"]),
                ("Producido por", metas["Producer"]),
                ("Fecha de creación", FormatPdfDate(metas["CreationDate"])),
                ("Última modificación", FormatPdfDate(metas["ModDate"])),
                ("Archivo", FilePath ?? "(sin guardar)"),
            };

            if (new FileInfo(FilePath ?? string.Empty).Exists)
            {
                var info = new FileInfo(FilePath!);
                filas.Insert(1, ("Tamaño del archivo", $"{info.Length / 1024.0 / 1024.0:0.##} MB"));
            }

            var ventana = new PropertiesWindow(DocumentName, filas)
            {
                Owner = Application.Current?.MainWindow,
            };

            ventana.ShowDialog();
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException or IOException)
        {
            StatusText = $"No se pudieron leer las propiedades: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    /// <summary>Convierte la fecha de PDF (<c>D:20261205120000Z</c>) a algo legible.</summary>
    private static string FormatPdfDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var digits = value.StartsWith("D:", StringComparison.Ordinal) ? value[2..] : value;
        if (digits.Length >= 14
            && DateTime.TryParseExact(
                digits[..14],
                "yyyyMMddHHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var date))
        {
            return date.ToString("g", CultureInfo.CurrentCulture);
        }

        return value;
    }

    [RelayCommand]
    private Task AddWatermark()    {
        if (_content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new WatermarkDialog(CurrentPage, Session?.PageCount ?? 1)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        var options = dialog.Options;
        return ApplyEditAsync(
            content => PdfStamping.AddWatermark(content, options, _password),
            $"Marca de agua «{options.Text}» aplicada.");
    }

    [RelayCommand]
    private Task AddPageNumbers()
    {
        if (_content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new PageNumbersDialog(Session?.PageCount ?? 1, _lastPageNumbers)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        var options = dialog.Options;
        var anterior = _lastPageNumbers;
        var reemplazar = dialog.ReplacePrevious && anterior is not null;
        _lastPageNumbers = options;

        return ApplyEditAsync(
            content =>
            {
                var trabajo = content;

                if (reemplazar)
                {
                    trabajo = PdfStamping.RemovePageNumberArea(trabajo, anterior!, out _, _password);
                }

                return PdfStamping.AddPageNumbers(trabajo, options, _password);
            },
            reemplazar ? "Numeración actualizada." : "Páginas numeradas.");
    }

    [RelayCommand]
    private Task FlattenForm()
    {
        if (_content is null)
        {
            return Task.CompletedTask;
        }

        var answer = MessageBox.Show(
            Application.Current?.MainWindow!,
            "Se fijarán los formularios y las anotaciones dentro de la página: dejarán de poder " +
            "editarse. El archivo original no cambia hasta que guardes.\n\n¿Continuar?",
            "Aplanar formulario",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.OK)
        {
            return Task.CompletedTask;
        }

        var flattened = 0;
        return ApplyEditAsync(
            content =>
            {
                flattened = PdfStamping.FlattenForm(content, out var result, _password);
                return result;
            },
            "Formulario aplanado.")
            .ContinueWith(_ => StatusText = $"Formulario aplanado en {flattened} página(s).");
    }

    [RelayCommand]
    private Task MovePageBack() => MovePage(CurrentPage - 2);

    [RelayCommand]
    private Task MovePageForward() => MovePage(CurrentPage);

    private Task MovePage(int targetIndex)
    {
        var session = Session;
        if (session is null || targetIndex < 0 || targetIndex >= session.PageCount)
        {
            return Task.CompletedTask;
        }

        var from = CurrentPage - 1;
        return ApplyEditAsync(
            content => PdfPageOperations.Move(content, from, targetIndex, _password),
            $"Página movida a la posición {targetIndex + 1}.",
            keepPage: targetIndex + 1);
    }

    [RelayCommand]
    private Task DeletePage()
    {
        var session = Session;
        if (session is null)
        {
            return Task.CompletedTask;
        }

        if (session.PageCount <= 1)
        {
            StatusText = "No se puede eliminar la única página del documento.";
            return Task.CompletedTask;
        }

        var index = CurrentPage - 1;
        return ApplyEditAsync(
            content => PdfPageOperations.Delete(content, [index], _password),
            $"Página {index + 1} eliminada.",
            keepPage: Math.Max(1, CurrentPage - 1));
    }

    [RelayCommand]
    private Task ExtractPage()
    {
        var session = Session;
        var content = _content;
        if (session is null || content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Extraer la página actual",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-pagina-{CurrentPage:000}.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        try
        {
            var page = CurrentPage - 1;
            var pdf = PdfPageOperations.Extract(content, [page], _password);
            File.WriteAllBytes(dialog.FileName, pdf);
            StatusText = $"Página {CurrentPage} guardada en {dialog.FileName}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo extraer la página: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    /// <summary>Añade al final del documento los PDF que se elijan.</summary>
    [RelayCommand]
    private Task MergeDocuments()
    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Unir PDF: elige los documentos que se añaden al final",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            Multiselect = true,
        };

        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0)
        {
            return Task.CompletedTask;
        }

        var extras = dialog.FileNames.Select(File.ReadAllBytes).ToList();
        var cuantos = extras.Count;
        return ApplyEditAsync(
            original => PiDF.Pdf.DocumentTools.Merge([original, .. extras], _password),
            $"{cuantos} documento(s) añadidos al final.");
    }

    /// <summary>
    /// Inserta las páginas de otro PDF justo después de la página actual, para poder
    /// intercalar documentos sin tener que unirlos al final.
    /// </summary>
    [RelayCommand]
    private Task InsertPages()
    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"Insertar PDF después de la página {CurrentPage}",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            Multiselect = false,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        byte[] extra;
        try
        {
            extra = File.ReadAllBytes(dialog.FileName);
        }
        catch (IOException exception)
        {
            StatusText = $"No se pudo leer el PDF: {exception.Message}";
            return Task.CompletedTask;
        }

        var despues = CurrentPage;
        return ApplyEditAsync(
            original => PdfPageOperations.Insert(original, extra, despues, _password),
            $"{Path.GetFileName(dialog.FileName)} insertado después de la página {despues}.",
            keepPage: despues + 1);
    }

    /// <summary>Crea un documento nuevo con una página en blanco y lo abre.</summary>
    [RelayCommand]
    private async Task NewDocument()
    {
        try
        {
            var bytes = await Task.Run(() => PdfPageOperations.CreateBlankDocument()).ConfigureAwait(true);
            await AbrirContenidoNuevoAsync(bytes, "Documento nuevo").ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is PdfiumException or IOException)
        {
            StatusText = $"No se pudo crear el documento: {exception.Message}";
        }
    }

    /// <summary>Añade una página en blanco al final, del mismo tamaño que la última.</summary>
    [RelayCommand]
    private Task AddBlankPage()
    {
        var session = Session;
        if (session is null)
        {
            StatusText = "Abre o crea un PDF antes de añadir páginas.";
            return Task.CompletedTask;
        }

        var ancho = PdfPageOperations.LetterWidth;
        var alto = PdfPageOperations.LetterHeight;

        if (session.PageCount > 0)
        {
            var ultima = session.Pages[session.PageCount - 1];
            ancho = ultima.Width;
            alto = ultima.Height;
        }

        return ApplyEditAsync(
            content => PdfPageOperations.AppendBlankPage(content, ancho, alto, _password),
            $"Página en blanco añadida al final ({ancho:0} × {alto:0} pt).",
            keepPage: session.PageCount + 1);
    }

    /// <summary>
    /// Mete imágenes en el documento como páginas completas, una detrás de otra, al final.
    /// </summary>
    [RelayCommand]
    private async Task InsertImagesAsPages()
    {
        var content = _content;
        if (content is null)
        {
            StatusText = "Abre o crea un PDF antes de añadir imágenes.";
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Imágenes para añadir como páginas",
            Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|Todos los archivos (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        StatusText = "Añadiendo las imágenes…";

        try
        {
            var paths = dialog.FileNames;
            var primeraNueva = Session?.PageCount ?? 0;

            var actualizado = await Task.Run(() =>
            {
                var imagenes = FromImages(paths);
                return PiDF.Pdf.DocumentTools.Merge([content, imagenes], _password);
            }).ConfigureAwait(true);

            var session = await PdfDocumentSession
                .OpenAsync(FilePath, actualizado, _password, _dispatcher)
                .ConfigureAwait(true);

            _content = actualizado;
            ReplaceSession(session);
            IsModified = true;

            ScrollToPageRequested?.Invoke(primeraNueva);
            StatusText = $"{paths.Length} imagen(es) añadidas como página(s), a partir de la {primeraNueva + 1}.";
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudieron añadir las imágenes: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Reconoce el texto de varias imágenes y crea un PDF: o solo con el texto, o con la
    /// imagen y el texto buscable encima.
    /// </summary>
    [RelayCommand]
    private async Task OcrImagesToPdf()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Imágenes para reconocer",
            Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|Todos los archivos (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        if (Ocr.OcrService.OwnEngineProblemMessage is not null)
        {
            IsBusy = true;
            StatusText = "Preparando el OCR…";

            try
            {
                var progreso = new Progress<string>(mensaje => StatusText = mensaje);
                _ = await Ocr.OcrService.EnsureOwnEngineAsync(progreso).ConfigureAwait(true);
            }
            finally
            {
                IsBusy = false;
            }
        }

        if (!Ocr.OcrService.IsAvailable)
        {
            StatusText = Ocr.OcrService.OwnEngineProblemMessage
                ?? "No hay ningún motor de OCR disponible.";
            return;
        }

        var soloTexto = MessageBox.Show(
            "¿Cómo quieres el PDF?\n\n" +
            "Sí: solo el texto, sin las imágenes (se puede editar y buscar).\n" +
            "No: las imágenes con el texto buscable encima (se ve igual que el original).",
            "Imágenes a PDF con OCR",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => (bool?)null,
        };

        if (soloTexto is null)
        {
            return;
        }

        var save = new SaveFileDialog
        {
            Title = "Guardar el PDF reconocido",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = "reconocido.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (save.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        StatusText = "Reconociendo las imágenes…";

        try
        {
            var paths = dialog.FileNames;

            var pdf = await Task.Run(async () =>
            {
                var paginas = new List<OcrTextPage>(paths.Length);

                foreach (var path in paths)
                {
                    var (bgra, ancho, alto) = LoadBitmap(await File.ReadAllBytesAsync(path).ConfigureAwait(false));
                    var lineas = await Ocr.OcrService.RecognizeAsync(bgra, ancho, alto).ConfigureAwait(false);

                    paginas.Add(new OcrTextPage(
                        PdfPageOperations.LetterWidth,
                        PdfPageOperations.LetterHeight,
                        lineas.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
                }

                if (soloTexto.Value)
                {
                    return OcrTextPdf.Create(paginas);
                }

                var imagenes = FromImages(paths);
                var (conTexto, _) = await OcrTextLayer
                    .ApplyAsync(imagenes, 0, paginas.Count - 1, null)
                    .ConfigureAwait(false);

                return conTexto;
            }).ConfigureAwait(true);

            await File.WriteAllBytesAsync(save.FileName, pdf).ConfigureAwait(true);

            StatusText = soloTexto.Value
                ? $"PDF de texto creado con {paths.Length} página(s)."
                : $"PDF creado con las imágenes y el texto buscable ({paths.Length} página(s)).";

            await LoadAsync(save.FileName).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is IOException
            or NotSupportedException
            or InvalidOperationException
            or PdfiumException)
        {
            StatusText = $"No se pudo reconocer: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Abre un contenido que no viene de un archivo: documento nuevo, por ejemplo.</summary>
    private async Task AbrirContenidoNuevoAsync(byte[] bytes, string nombre)
    {
        var session = await PdfDocumentSession
            .OpenAsync(null, bytes, null, _dispatcher)
            .ConfigureAwait(true);

        FilePath = null;
        _password = null;
        _content = bytes;

        ReplaceSession(session, resetView: true);
        IsModified = true;

        StatusText = $"{nombre}: una página en blanco. Guarda para conservarlo.";
    }

    /// <summary>Pasa una imagen a BGRA de 32 bits, que es lo que come el OCR.</summary>
    private static (byte[] Bgra, int Width, int Height) LoadBitmap(byte[] datos)
    {
        using var stream = new MemoryStream(datos);

        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat,
            BitmapCacheOption.OnLoad);

        var frame = decoder.Frames[0];
        var convertida = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);

        var stride = convertida.PixelWidth * 4;
        var buffer = new byte[stride * convertida.PixelHeight];
        convertida.CopyPixels(buffer, stride, 0);

        return (buffer, convertida.PixelWidth, convertida.PixelHeight);
    }

    /// <summary>Guarda cada página del documento como un PDF suelto.</summary>
    [RelayCommand]
    private Task SplitDocument()
    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        var pageCount = Session?.PageCount ?? 1;
        var dialog = new SplitDialog(pageCount)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        using var folderDialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Carpeta donde guardar las partes",
            UseDescriptionForTitle = true,
        };

        if (folderDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
        {
            return Task.CompletedTask;
        }

        try
        {
            var tramos = dialog.Ranges;
            var baseNombre = Path.GetFileNameWithoutExtension(DocumentName);

            for (var index = 0; index < tramos.Count; index++)
            {
                var (primera, ultima) = tramos[index];
                var parte = PiDF.Pdf.DocumentTools.ExtractRange(content, primera - 1, ultima - 1, _password);

                var nombre = primera == ultima
                    ? $"{baseNombre}-pagina{primera:000}.pdf"
                    : $"{baseNombre}-{primera:000}-{ultima:000}.pdf";

                File.WriteAllBytes(Path.Combine(folderDialog.SelectedPath, nombre), parte);
            }

            var detalle = tramos.Count == pageCount
                ? $"{tramos.Count} archivo(s), una página por archivo"
                : $"{tramos.Count} archivo(s)";

            StatusText = $"{detalle} en {folderDialog.SelectedPath}";

            if (dialog.OpenFolder)
            {
                _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = folderDialog.SelectedPath,
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo dividir el documento: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Reduce el peso del PDF volviendo a dibujar cada página como JPEG. La página conserva
    /// su tamaño, pero el texto deja de poder seleccionarse: sirve para escaneos o para
    /// enviar el documento por correo sin que ocupe decenas de megas.
    /// </summary>
    [RelayCommand]
    private async Task CompressDocument()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar el PDF comprimido",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-comprimido.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        StatusText = "Comprimiendo el documento…";

        try
        {
            var resultado = await Task.Run(() =>
            {
                const int dpi = 110;
                const int calidad = 55;

                using var documento = PdfiumDocument.Load(content, _password);
                var paginas = new List<ImageToPdf.JpegPage>(documento.PageCount);

                for (var index = 0; index < documento.PageCount; index++)
                {
                    using var pagina = documento.LoadPage(index);

                    var ancho = Math.Max(1, (int)Math.Round(pagina.Width * dpi / 72.0));
                    var alto = Math.Max(1, (int)Math.Round(pagina.Height * dpi / 72.0));
                    var buffer = new byte[ancho * alto * 4];

                    pagina.RenderPage(buffer, ancho, alto, ancho * 4);
                    paginas.Add(new ImageToPdf.JpegPage(
                        EncodeJpeg(buffer, ancho, alto, calidad),
                        pagina.Width,
                        pagina.Height));
                }

                return ImageToPdf.FromJpegsWithSize(paginas);
            });

            await File.WriteAllBytesAsync(dialog.FileName, resultado);

            var antes = content.Length / 1024.0;
            var despues = resultado.Length / 1024.0;
            var ahorro = antes > 0 ? (1 - (despues / antes)) * 100 : 0;

            StatusText = ahorro > 0
                ? $"Comprimido: {antes:0} KB → {despues:0} KB ({ahorro:0} % menos). El texto ya no se puede seleccionar."
                : $"El resultado pesa {despues:0} KB, más que el original ({antes:0} KB): el documento ya estaba optimizado.";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo comprimir el documento: {exception.Message}";
        }
    }

    /// <summary>
    /// Limpia el archivo sin tocar lo que se ve: reescribe el PDF y se queda solo con lo que se
    /// usa. El texto sigue siendo seleccionable, al contrario que con «Comprimir».
    /// </summary>
    [RelayCommand]
    private async Task OptimizeDocument()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        StatusText = "Limpiando el documento…";

        try
        {
            var (resultado, ahorro) = await Task.Run(() =>
            {
                var limpio = PdfOptimizer.Rewrite(content, out var ahorrados, _password);
                return (limpio, ahorrados);
            });

            if (ahorro <= 0)
            {
                StatusText = "El documento ya estaba limpio: no hay nada que quitar.";
                return;
            }

            await ApplyEditAsync(
                _ => resultado,
                $"Documento limpio: {ahorro / 1024.0:0} KB menos. El texto sigue siendo seleccionable.");
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo limpiar el documento: {exception.Message}";
        }
    }

    private static byte[] EncodeJpeg(byte[] bgra, int ancho, int alto, int calidad)    {
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(
            ancho, alto, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, bgra, ancho * 4);
        bitmap.Freeze();

        var encoder = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = calidad };
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

        using var memoria = new MemoryStream();
        encoder.Save(memoria);
        return memoria.ToArray();
    }

    /// <summary>
    /// Reconoce el texto de un PDF escaneado con el motor de OCR de Windows y lo guarda
    /// en un archivo de texto. Pregunta antes si se reconoce solo la página actual.
    /// </summary>
    [RelayCommand]
    private async Task RecognizeText()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        if (Ocr.OcrService.OwnEngineProblemMessage is not null)
        {
            // El motor propio no encuentra sus datos de idioma: se descargan una vez en la
            // carpeta del usuario y se reintenta. Si no hay red, se sigue con lo que haya.
            IsBusy = true;
            StatusText = "Descargando los datos de OCR…";

            try
            {
                var progreso = new Progress<string>(mensaje => StatusText = mensaje);
                _ = await Ocr.OcrService.EnsureOwnEngineAsync(progreso).ConfigureAwait(true);
            }
            finally
            {
                IsBusy = false;
            }
        }

        if (!Ocr.OcrService.IsAvailable)
        {
            StatusText = Ocr.OcrService.OwnEngineProblemMessage
                ?? "No hay ningún motor de OCR disponible. Instala un idioma de reconocimiento en Windows.";
            return;
        }

        var pageCount = Session?.PageCount ?? 1;
        var dialog = new OcrDialog(CurrentPage, pageCount)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var onlyCurrentPage = dialog.OnlyCurrentPage;
        var language = dialog.SelectedLanguage;
        var addTextLayer = dialog.AddTextLayer;
        var firstPage = onlyCurrentPage ? CurrentPage - 1 : 0;
        var lastPage = onlyCurrentPage ? CurrentPage - 1 : pageCount - 1;

        IsBusy = true;
        StatusText = "Reconociendo texto…";

        try
        {
            var (texto, detectedLanguage) = await Task.Run(async () =>
            {
                var builder = new System.Text.StringBuilder();
                var chosen = language;

                using var documento = PdfiumDocument.Load(content, _password);

                for (var index = firstPage; index <= lastPage; index++)
                {
                    using var pagina = documento.LoadPage(index);

                    var ancho = Math.Max(1, (int)Math.Round(pagina.Width * OcrTextLayer.Dpi / 72.0));
                    var alto = Math.Max(1, (int)Math.Round(pagina.Height * OcrTextLayer.Dpi / 72.0));
                    var buffer = new byte[ancho * alto * 4];

                    pagina.RenderPage(buffer, ancho, alto, ancho * 4);

                    // El idioma se detecta una sola vez, con la primera página.
                    chosen ??= Ocr.OcrService.DetectLanguage(buffer, ancho, alto);

                    var lineas = await Ocr.OcrService
                        .RecognizeAsync(buffer, ancho, alto, chosen)
                        .ConfigureAwait(false);

                    if (!onlyCurrentPage)
                    {
                        builder.AppendLine(CultureInfo.InvariantCulture, $"--- Página {index + 1} ---");
                    }

                    builder.AppendLine(lineas.Length > 0 ? lineas : "(sin texto reconocible)");
                    builder.AppendLine();
                }

                return (builder.ToString().TrimEnd(), chosen);
            }).ConfigureAwait(true);

            var caracteres = texto.Count(c => !char.IsWhiteSpace(c));
            StatusText = detectedLanguage is null
                ? $"Texto reconocido: {caracteres} caracteres."
                : $"Texto reconocido en «{detectedLanguage}»: {caracteres} caracteres.";

            var vista = texto.Length > 1200 ? texto[..1200] + "\n…" : texto;
            MessageBox.Show(vista, "Texto reconocido", MessageBoxButton.OK, MessageBoxImage.Information);

            if (addTextLayer)
            {
                await ApplyTextLayerAsync(firstPage, lastPage);
            }
        }
        catch (Exception exception) when (exception is IOException
            or InvalidOperationException
            or PdfiumException
            or System.Reflection.TargetInvocationException
            or TypeInitializationException
            or DllNotFoundException)
        {
            StatusText = $"No se pudo reconocer el texto: {exception.GetBaseException().Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Escribe la capa de texto invisible del OCR en las páginas indicadas (0-based).
    /// </summary>
    private async Task ApplyTextLayerAsync(int firstPage, int lastPage)
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        StatusText = "Añadiendo la capa de texto…";

        try
        {
            var (updated, result) = await OcrTextLayer
                .ApplyAsync(content, firstPage, lastPage, _password)
                .ConfigureAwait(true);

            if (result.Words == 0)
            {
                StatusText = "No se reconoció texto que añadir. El PDF no ha cambiado.";
                return;
            }

            var newSession = await PdfDocumentSession
                .OpenAsync(FilePath, updated, _password, _dispatcher)
                .ConfigureAwait(true);

            _content = updated;
            ReplaceSession(newSession);
            IsModified = true;

            StatusText = $"Capa de texto añadida: {result.Words} palabras en {result.Pages} página(s). Guarda para conservarla.";
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException or IOException)
        {
            StatusText = $"No se pudo añadir la capa de texto: {exception.Message}";
        }
    }
    /// <summary>
    /// Lista los campos de formulario del documento y deja rellenarlos. Los valores se
    /// escriben como anotaciones de formulario reales: los ve cualquier lector de PDF.
    /// </summary>
    [RelayCommand]
    private async Task FillFormFields()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        IReadOnlyList<PdfFormField> fields;

        try
        {
            fields = await Task.Run(() => PdfPageOperations.GetFormFields(content, _password));
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudieron leer los campos del formulario: {exception.Message}";
            return;
        }

        if (fields.Count == 0)
        {
            StatusText = "Este documento no tiene campos de formulario que rellenar.";
            return;
        }

        var window = new FormFieldsWindow(fields)
        {
            Owner = Application.Current?.MainWindow,
        };

        if (window.ShowDialog() != true)
        {
            return;
        }

        var values = window.ChangedValues;
        if (values.Count == 0)
        {
            StatusText = "No has cambiado ningún campo.";
            return;
        }

        await ApplyEditAsync(
            actual => PdfPageOperations.FillForm(actual, values, out _, _password),
            $"Formulario rellenado: {values.Count} campo(s). Guarda para conservarlo.",
            keepPage: CurrentPage);
    }

    /// <summary>Guarda los valores del formulario en un FDF, que entienden Acrobat y Foxit.</summary>
    [RelayCommand]
    private async Task ExportFdf()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        IReadOnlyList<PdfFormField> fields;

        try
        {
            fields = await Task.Run(() => PdfPageOperations.GetFormFields(content, _password));
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudieron leer los campos del formulario: {exception.Message}";
            return;
        }

        if (fields.Count == 0)
        {
            StatusText = "Este documento no tiene campos de formulario que guardar.";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar datos del formulario",
            Filter = "Datos de formulario FDF (*.fdf)|*.fdf",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-formulario.fdf",
            DefaultExt = ".fdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(dialog.FileName, Fdf.Write(fields));
            StatusText = $"Datos del formulario guardados en «{Path.GetFileName(dialog.FileName)}».";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText = $"No se pudo guardar el FDF: {exception.Message}";
        }
    }

    /// <summary>Rellena el formulario con los valores de un FDF.</summary>
    [RelayCommand]
    private async Task ImportFdf()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "Abrir datos de formulario",
            Filter = "Datos de formulario FDF (*.fdf)|*.fdf|Todos los archivos (*.*)|*.*",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IReadOnlyDictionary<string, string> values;

        try
        {
            values = Fdf.Read(await File.ReadAllBytesAsync(dialog.FileName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            StatusText = $"No se pudo leer el archivo FDF: {exception.Message}";
            return;
        }

        if (values.Count == 0)
        {
            StatusText = "El archivo FDF no tiene valores que aplicar.";
            return;
        }

        try
        {
            await ApplyEditAsync(
                actual => PdfPageOperations.FillForm(actual, values, out _, _password),
                $"Formulario rellenado desde el FDF: {values.Count} valor(es). Guarda para conservarlo.",
                keepPage: CurrentPage);
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo rellenar el formulario: {exception.Message}";
        }
    }

    /// <summary>
    /// Compara el documento abierto con otro PDF y enseña, página a página, las líneas que
    /// se han quitado y las que se han añadido.
    /// </summary>
    [RelayCommand]
    private async Task CompareWith()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Comparar con otro PDF",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            Multiselect = false,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        byte[] other;
        try
        {
            other = File.ReadAllBytes(dialog.FileName);
        }
        catch (IOException exception)
        {
            StatusText = $"No se pudo leer el PDF: {exception.Message}";
            return;
        }

        IReadOnlyList<PageDifference> differences;
        try
        {
            differences = await Task.Run(() => PdfComparer.Compare(content, other, _password));
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudieron comparar los documentos: {exception.Message}";
            return;
        }

        var name = Path.GetFileName(dialog.FileName);
        StatusText = differences.Count == 0
            ? $"«{name}» tiene el mismo texto que el documento abierto."
            : $"{differences.Count} página(s) con cambios respecto a «{name}».";

        var window = new CompareWindow(differences, name)
        {
            Owner = Application.Current?.MainWindow,
        };

        window.ShowDialog();
    }

    /// <summary>
    /// Crea un PDF a partir de imágenes (una página por imagen), conservando su proporción
    /// a 96 ppp. Sirve para juntar fotos o capturas en un documento.
    /// </summary>
    [RelayCommand]
    private async Task ImagesToPdf()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Elige las imágenes del PDF",
            Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|Todos los archivos (*.*)|*.*",
            Multiselect = true,
        };

        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0)
        {
            return;
        }

        var save = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar el PDF con las imágenes",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = "imagenes.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (save.ShowDialog() != true)
        {
            return;
        }

        try
        {
            StatusText = "Creando el PDF con las imágenes…";

            var paths = dialog.FileNames;
            var pdf = await Task.Run(() => FromImages(paths));
            await File.WriteAllBytesAsync(save.FileName, pdf);

            StatusText = $"{paths.Length} imagen(es) en {Path.GetFileName(save.FileName)}.";
            await LoadAsync(save.FileName);
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or InvalidOperationException)
        {
            StatusText = $"No se pudo crear el PDF: {exception.Message}";
        }
    }

    private static byte[] FromImages(string[] paths)
    {
        var pages = new List<ImageToPdf.JpegPage>(paths.Length);

        foreach (var path in paths)
        {
            using var stream = File.OpenRead(path);

            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);

            var frame = decoder.Frames[0];

            // El PDF guarda JPEG, así que se recodifica: sirve para PNG, BMP y TIFF.
            var encoder = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame));

            using var memory = new MemoryStream();
            encoder.Save(memory);

            // 96 ppp de pantalla convertidos a puntos (72 por pulgada).
            pages.Add(new ImageToPdf.JpegPage(
                memory.ToArray(),
                frame.PixelWidth * 72.0 / 96.0,
                frame.PixelHeight * 72.0 / 96.0));
        }

        return ImageToPdf.FromJpegsWithSize(pages);
    }

    /// <summary>Guarda la página actual como imagen PNG a 150 ppp.</summary>
    [RelayCommand]
    private Task ExportPageToPng()
    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar la página como imagen",
            Filter = "Imagen PNG (*.png)|*.png",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-pagina-{CurrentPage:000}.png",
            AddExtension = true,
            DefaultExt = ".png",
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        try
        {
            const int dpi = 150;
            using var documento = PdfiumDocument.Load(content, _password);
            using var pagina = documento.LoadPage(CurrentPage - 1);

            var ancho = Math.Max(1, (int)Math.Round(pagina.Width * dpi / 72.0));
            var alto = Math.Max(1, (int)Math.Round(pagina.Height * dpi / 72.0));

            var buffer = new byte[ancho * alto * 4];
            pagina.RenderPage(buffer, ancho, alto, ancho * 4);

            using var memoria = new MemoryStream();
            PiDF.Core.Imaging.PngWriter.WriteFromBgra(memoria, buffer, ancho, alto, ancho * 4);
            File.WriteAllBytes(dialog.FileName, memoria.ToArray());

            StatusText = $"Página {CurrentPage} guardada como imagen ({ancho}×{alto} px).";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo exportar la imagen: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Pregunta cómo debe ser la firma (nombre, «Firmado por», fecha y raya) y luego deja
    /// al usuario hacer clic en el sitio exacto donde la quiere.
    /// </summary>
    [RelayCommand]
    private Task StampSignature()
    {
        if (Session is null)
        {
            return Task.CompletedTask;
        }

        var dialogo = new StampSignatureDialog
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialogo.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        _selloPendiente = dialogo.Sello;
        IsSignatureStampMode = true;
        StatusText = "Haz clic en la página donde quieres la firma.";
        return Task.CompletedTask;
    }

    /// <summary>Escribe la firma configurada en el punto donde el usuario hizo clic.</summary>
    public Task StampSignatureAtAsync(int pageIndex, double x, double y)
    {
        var sello = _selloPendiente;
        if (sello is null || _content is null)
        {
            return Task.CompletedTask;
        }

        _selloPendiente = null;
        IsSignatureStampMode = false;

        var session = Session;
        if (session is null || pageIndex < 0 || pageIndex >= session.PageCount)
        {
            return Task.CompletedTask;
        }

        var alto = session.Pages[pageIndex].Height;

        // El clic marca la esquina superior izquierda del texto.
        var medioAnchoTexto = sello.Text.Length * sello.FontSize * 0.25;
        var centroX = x + medioAnchoTexto;
        var centroY = alto - y - (sello.FontSize / 2);

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return content;
                }

                using var pagina = documento.LoadPage(pageIndex);

                if (!PdfPageContent.AddText(
                        pagina, sello.Text, centroX, centroY, sello.FontSize, 0x1F, 0x29, 0x37))
                {
                    return content;
                }

                var medioAncho = medioAnchoTexto + 6;
                var rayaY = sello.Line switch
                {
                    SignatureLine.Above => centroY + sello.FontSize,
                    SignatureLine.Below => centroY - sello.FontSize,
                    _ => 0,
                };

                if (sello.Line != SignatureLine.None)
                {
                    _ = PdfPageContent.StrokeLine(
                        pagina,
                        centroX - medioAncho,
                        rayaY,
                        centroX + medioAncho,
                        rayaY,
                        0x66,
                        0x66,
                        0x66,
                        0.8);
                }

                return documento.SaveBytes();
            },
            $"Firma puesta en la página {pageIndex + 1}.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>
    /// Firma a mano alzada: se dibuja con el ratón y se estampa como trazo real en la página
    /// actual. La firma se puede recordar para las próximas veces.
    /// </summary>
    [RelayCommand]
    private Task SignWithDrawing()
    {
        var session = Session;
        if (session is null || _content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new SignatureWindow
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        var strokes = dialog.Strokes;
        if (strokes.Length == 0)
        {
            return Task.CompletedTask;
        }

        if (dialog.Remember)
        {
            try
            {
                SignatureStore.Save(dialog.CanvasSize.Width, dialog.CanvasSize.Height, strokes);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                StatusText = $"La firma se aplicó, pero no se pudo recordar: {exception.Message}";
            }
        }

        var pageIndex = CurrentPage - 1;
        var page = session.Pages[pageIndex];

        // La firma ocupa un cuarto del ancho de la página y se coloca en el centro.
        var canvas = dialog.CanvasSize;
        var scale = page.Width * 0.25 / Math.Max(1, canvas.Width);
        var centerX = page.Width / 2;
        var centerY = page.Height / 2;

        var placed = strokes
            .Select(points => (IReadOnlyList<AnnotationPoint>)points
                .Select(point => new AnnotationPoint(
                    centerX + ((point.X - (canvas.Width / 2)) * scale),
                    centerY + (((canvas.Height / 2) - point.Y) * scale)))
                .ToArray())
            .ToArray();

        return AddInkStrokesAsync(pageIndex, placed, "Firma estampada");
    }

    /// <summary>Aplica varios trazos de tinta de una vez, para que una firma sea una sola edición.</summary>
    private Task AddInkStrokesAsync(
        int pageIndex,
        IReadOnlyList<AnnotationPoint>[] strokes,
        string description)
    {
        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);

                var annotations = new List<Annotation>(strokes.Length);
                foreach (var points in strokes)
                {
                    if (points.Count < 2)
                    {
                        continue;
                    }

                    var left = points.Min(point => point.X);
                    var right = points.Max(point => point.X);
                    var bottom = points.Min(point => point.Y);
                    var top = points.Max(point => point.Y);

                    annotations.Add(new Annotation
                    {
                        Page = pageIndex,
                        Kind = AnnotationKind.Ink,
                        Rect = new AnnotationRect(
                            left, bottom, Math.Max(right, left + 1), Math.Max(top, bottom + 1)),
                        Points = points,
                        Color = InkColor,
                        Author = Environment.UserName,
                    });
                }

                AnnotationBridge.Apply(documento, annotations, InkWidth);
                return documento.SaveBytes();
            },
            $"{description} en la página {pageIndex + 1}. Guarda para conservarla.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>
    /// Decide qué impresora es para etiquetas y cuál para documentos. Lo elegido se guarda y
    /// se usa al imprimir sin volver a preguntar.
    /// </summary>
    [RelayCommand]
    private void OpenPrinters()
    {
        var ventana = new PrintersWindow(_settings) { Owner = Application.Current?.MainWindow };

        StatusText = ventana.ShowDialog() == true
            ? "Impresoras guardadas para este equipo."
            : StatusText;
    }

    /// <summary>Impresora fijada para documentos; vacío usa la predeterminada de Windows.</summary>
    public string? DocumentPrinter => _settings.DocumentPrinter;

    /// <summary>Guarda el texto de la página actual en un archivo de texto.</summary>
    [RelayCommand]
    private Task ExportPageText()    {
        var content = _content;
        if (content is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Guardar el texto de la página",
            Filter = "Texto (*.txt)|*.txt",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-pagina-{CurrentPage:000}.txt",
            AddExtension = true,
            DefaultExt = ".txt",
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        try
        {
            using var documento = PdfiumDocument.Load(content, _password);
            var layout = documento.GetTextLayout(CurrentPage - 1);

            File.WriteAllText(dialog.FileName, layout.Text, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            StatusText = layout.Text.Length == 0
                ? $"La página {CurrentPage} no tiene texto seleccionable (puede ser un escaneo)."
                : $"Texto de la página {CurrentPage} guardado en {dialog.FileName}";
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or PdfiumException)
        {
            StatusText = $"No se pudo guardar el texto: {exception.Message}";
        }

        return Task.CompletedTask;
    }

    private async Task ApplyEditAsync(Func<byte[], byte[]> transform, string status, int? keepPage = null, int? onlyPage = null)
    {
        var session = Session;
        var content = _content;
        if (session is null || content is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var updated = await Task.Run(() => transform(content)).ConfigureAwait(true);

            // Si el cambio es de una sola página, la sesión nueva reutiliza el identificador y
            // solo se descarta esa página: el resto sigue pintado, sin volver a cargar el
            // documento entero ni repintar todas las miniaturas.
            PdfDocumentSession nueva;
            bool mismoNumero;

            if (onlyPage is int pagina)
            {
                (nueva, mismoNumero) = await PdfDocumentSession
                    .ReopenAsync(session, updated, pagina)
                    .ConfigureAwait(true);

                if (mismoNumero)
                {
                    PdfDocumentSession.InvalidatePage(nueva.Id, pagina);
                }
                else
                {
                    PdfDocumentSession.InvalidateAll(nueva.Id);
                }
            }
            else
            {
                nueva = await PdfDocumentSession
                    .OpenAsync(FilePath, updated, _password, _dispatcher)
                    .ConfigureAwait(true);

                mismoNumero = nueva.PageCount == session.PageCount;
            }

            Traza($"edicion: {reloj.ElapsedMilliseconds} ms, {nueva.PageCount} paginas, solo {(onlyPage is int p ? p.ToString(CultureInfo.CurrentCulture) : "todas")}");

            _content = updated;
            ReplaceSession(nueva, keepTiles: onlyPage is not null);
            IsModified = true;

            // Se recupera el punto exacto de lectura: página y desplazamiento dentro de ella.
            EditViewRestoreRequested?.Invoke();

            StatusText = status;
        }
        catch (Exception exception) when (exception is InvalidOperationException or PdfiumException or IOException)
        {
            StatusText = $"No se pudo aplicar el cambio: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task Save()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        if (FilePath is null)
        {
            await SaveAs().ConfigureAwait(true);
            return;
        }

        try
        {
            var backup = FilePath + ".bak";
            await Task.Run(() => File.Copy(FilePath, backup, overwrite: true)).ConfigureAwait(true);
            await File.WriteAllBytesAsync(FilePath, content).ConfigureAwait(true);
            IsModified = false;
            StatusText = $"Guardado en {FilePath} (copia previa: {Path.GetFileName(backup)}).";
        }
        catch (IOException exception)
        {
            StatusText = $"No se pudo guardar: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar como",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = DocumentName,
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(dialog.FileName, content).ConfigureAwait(true);
            FilePath = dialog.FileName;
            IsModified = false;
            OnPropertyChanged(nameof(DocumentName));
            UpdateTitle();
            StatusText = $"Guardado en {dialog.FileName}";
        }
        catch (IOException exception)
        {
            StatusText = $"No se pudo guardar: {exception.Message}";
        }
    }

    [RelayCommand]
    private void RequestLabels() => LabelsRequested?.Invoke();

    [RelayCommand]
    private void RequestPrint() => PrintRequested?.Invoke();

    [RelayCommand]
    private void RequestCloud() => CloudRequested?.Invoke();

    // --- Selección de texto -----------------------------------------------------

    public bool HasTextSelection => TextSelection is { IsEmpty: false };

    /// <summary>Registra la selección que el usuario acaba de hacer en una página.</summary>
    public void SetTextSelection(int pageIndex, int start, int length)
    {
        if (length <= 0)
        {
            ClearTextSelection();
            return;
        }

        var selection = new PdfTextSelection(pageIndex, start, length);
        TextSelection = selection;
        OnPropertyChanged(nameof(HasTextSelection));
        _ = UpdateSelectedTextAsync(selection);
    }

    private async Task UpdateSelectedTextAsync(PdfTextSelection selection)
    {
        var session = Session;
        if (session is null)
        {
            return;
        }

        try
        {
            var layout = await session.GetTextLayoutAsync(selection.PageIndex).ConfigureAwait(true);
            if (session != Session || TextSelection != selection)
            {
                return;
            }

            SelectedText = layout.GetText(selection.Start, selection.Length);
            StatusText = SelectedText.Length > 0
                ? $"{SelectedText.Length} carácter(es) seleccionados · Ctrl+C para copiar"
                : StatusText;
        }
        catch (PdfiumException exception)
        {
            StatusText = $"No se pudo leer el texto: {exception.Message}";
        }
    }

    [RelayCommand]
    public void ClearTextSelection()
    {
        TextSelection = null;
        SelectedText = string.Empty;
        OnPropertyChanged(nameof(HasTextSelection));
    }

    [RelayCommand]
    private void CopySelection()
    {
        if (SelectedText.Length == 0 || TextSelection is not { } selection)
        {
            StatusText = "Selecciona texto con el ratón antes de copiar.";
            return;
        }

        try
        {
            Clipboard.SetText(SelectedText);
            StatusText = $"Copiados {SelectedText.Length} carácter(es).";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            StatusText = "No se pudo copiar: el portapapeles está ocupado.";
        }
    }

    /// <summary>Selecciona todo el texto de la página actual.</summary>
    public async Task SelectAllTextAsync()
    {
        var session = Session;
        if (session is null)
        {
            return;
        }

        var pageIndex = Math.Clamp(CurrentPage - 1, 0, session.PageCount - 1);
        var layout = await session.GetTextLayoutAsync(pageIndex).ConfigureAwait(true);

        if (layout.Text.Length == 0)
        {
            StatusText = "La página actual no tiene texto seleccionable.";
            return;
        }

        SetTextSelection(pageIndex, 0, layout.Text.Length);
    }

    // --- Búsqueda ---------------------------------------------------------------

    [RelayCommand]
    public void OpenSearch() => IsSearchOpen = true;

    [RelayCommand]
    public void CloseSearch()
    {
        IsSearchOpen = false;
        SearchHighlights = null;
        SearchStatus = string.Empty;
        _searchHits = [];
        _searchHitIndex = -1;
        _searchQuery = string.Empty;
    }

    [RelayCommand]
    private Task SearchNext() => RunSearchAsync(forward: true);

    [RelayCommand]
    private Task SearchPrevious() => RunSearchAsync(forward: false);

    /// <summary>
    /// Busca el texto escrito y salta a la primera coincidencia; si ya se buscó lo
    /// mismo, avanza o retrocede a la siguiente.
    /// </summary>
    private async Task RunSearchAsync(bool forward)
    {
        var session = Session;
        if (session is null)
        {
            StatusText = "Abre un PDF antes de buscar.";
            return;
        }

        var query = SearchText.Trim();
        if (query.Length == 0)
        {
            SearchHighlights = null;
            SearchStatus = string.Empty;
            return;
        }

        if (!string.Equals(query, _searchQuery, StringComparison.Ordinal) || _searchHits.Count == 0)
        {
            IsBusy = true;
            try
            {
                _searchHits = await session.SearchAsync(query).ConfigureAwait(true);
                _searchQuery = query;
                _searchHitIndex = _searchHits.Count == 0 ? -1 : forward ? 0 : _searchHits.Count - 1;
            }
            catch (PdfiumException exception)
            {
                StatusText = $"No se pudo buscar: {exception.Message}";
                return;
            }
            finally
            {
                IsBusy = false;
            }
        }
        else
        {
            var count = _searchHits.Count;
            _searchHitIndex = ((_searchHitIndex + (forward ? 1 : -1)) % count + count) % count;
        }

        ApplySearchHighlights();
    }

    private void ApplySearchHighlights()
    {
        if (_searchHitIndex < 0 || _searchHits.Count == 0)
        {
            SearchHighlights = null;
            SearchStatus = "Sin resultados";
            return;
        }

        var current = _searchHits[_searchHitIndex];

        var highlights = new List<PdfSearchHighlight>(_searchHits.Count);
        for (var index = 0; index < _searchHits.Count; index++)
        {
            var hit = _searchHits[index];
            highlights.Add(new PdfSearchHighlight(hit.PageIndex, hit.Start, hit.Length, index == _searchHitIndex));
        }

        // La lista se sustituye entera: así las páginas se vuelven a dibujar.
        SearchHighlights = highlights;
        SearchStatus = $"{_searchHitIndex + 1} de {_searchHits.Count}";

        if (Session is not null && CurrentPage - 1 != current.PageIndex)
        {
            CurrentPage = current.PageIndex + 1;
            ScrollToPageRequested?.Invoke(current.PageIndex);
        }
    }

    // --- Recorte por arrastre ---------------------------------------------------

    /// <summary>Se puede arrastrar una zona cuando hay un modo de marcado activo.</summary>
    public bool CanSelectArea =>
        IsSelectionMode
        || IsAreaSelectMode
        || IsSignatureStampMode
        || IsRedactionMode
        || IsFieldMode
        || IsSignatureMode
        || IsTextMode
        || IsCoverMode
        || IsLinkMode;

    /// <summary>Modo «marcar zona»: seleccionar un trozo de la hoja para copiarlo, cortarlo o borrarlo.</summary>
    [ObservableProperty]
    private bool _isAreaSelectMode;

    /// <summary>Modo «firma estampada»: el siguiente clic coloca la firma configurada.</summary>
    [ObservableProperty]
    private bool _isSignatureStampMode;

    private SignatureStamp? _selloPendiente;

    partial void OnIsSignatureStampModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Sello);
            StatusText = "Haz clic en la página donde quieres la firma.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsAreaSelectModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Zona);
            StatusText = "Selecciona arrastrando un marco sobre la página. Al soltar tendrás las opciones.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsLinkModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Enlace);
            StatusText = "Arrastra sobre la página la zona que quieres que abra el enlace.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsTextModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Texto);
            StatusText = "Arrastra sobre la página el recuadro donde quieres escribir.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsCoverModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Tapar);
            StatusText = "Arrastra sobre la página lo que quieres tapar (no lo borra: lo oculta).";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsImageMoveModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Imagen);
            StatusText = "Arrastra una imagen de la página para moverla.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsSelectionModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Recortar);
            StatusText = "Arrastra sobre la hoja para marcar la etiqueta o la zona que quieres recortar.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsSignatureModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Firma);
            StatusText = "Arrastra sobre la página el recuadro donde irá la firma.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsRedactionModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Redactar);
            StatusText = "Arrastra sobre la página para marcar la zona que se va a borrar.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    partial void OnIsFieldModeChanged(bool value)
    {
        if (value)
        {
            ApagarModosExcepto(MarcadoMode.Campo);
            StatusText = "Arrastra sobre la página para marcar dónde va el campo de formulario.";
        }

        OnPropertyChanged(nameof(CanSelectArea));
    }

    /// <summary>Los modos de marcado son excluyentes: activar uno apaga todos los demás.</summary>
    private void ApagarModosExcepto(MarcadoMode activo)
    {
        // La mano y las herramientas de marcar se estorban: usan el mismo arrastre.
        IsHandMode = false;

        if (activo != MarcadoMode.Recortar)
        {
            IsSelectionMode = false;
        }

        if (activo != MarcadoMode.Redactar)
        {
            IsRedactionMode = false;
        }

        if (activo != MarcadoMode.Campo)
        {
            IsFieldMode = false;
        }

        if (activo != MarcadoMode.Firma)
        {
            IsSignatureMode = false;
        }

        if (activo != MarcadoMode.Texto)
        {
            IsTextMode = false;
        }

        if (activo != MarcadoMode.Tapar)
        {
            IsCoverMode = false;
        }

        if (activo != MarcadoMode.Imagen)
        {
            IsImageMoveMode = false;
        }

        if (activo != MarcadoMode.Enlace)
        {
            IsLinkMode = false;
        }

        if (activo != MarcadoMode.Zona)
        {
            IsAreaSelectMode = false;
        }

        if (activo != MarcadoMode.Sello)
        {
            IsSignatureStampMode = false;
        }
    }

    private enum MarcadoMode
    {
        Recortar,
        Redactar,
        Campo,
        Firma,
        Texto,
        Tapar,
        Imagen,
        Enlace,
        Zona,
        Sello,
    }

    /// <summary>Registra la zona que el usuario acaba de arrastrar sobre una página.</summary>
    public void SetCropSelection(int pageIndex, Rect rect)
    {
        var session = Session;
        if (session is null || pageIndex < 0 || pageIndex >= session.PageCount || rect.IsEmpty)
        {
            return;
        }

        if (IsLinkMode)
        {
            var zona = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (zona.Width < 8 || zona.Height < 8)
            {
                return;
            }

            IsLinkMode = false;
            _ = AddLinkAsync(pageIndex, zona);
            return;
        }

        if (IsTextMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 20 || area.Height < 10)
            {
                return;
            }

            PendingText = new CropSelection(pageIndex, area);
            IsTextMode = false;

            OnPropertyChanged(nameof(HasPendingText));
            OnPropertyChanged(nameof(PendingTextText));
            StatusText = "Zona marcada. Pulsa «Escribir» para poner el texto.";
            return;
        }

        if (IsCoverMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 4 || area.Height < 4)
            {
                return;
            }

            PendingCover = new CropSelection(pageIndex, area);
            IsCoverMode = false;

            OnPropertyChanged(nameof(HasPendingCover));
            OnPropertyChanged(nameof(PendingCoverText));
            StatusText = "Zona marcada. Pulsa «Tapar» para ocultarla con blanco.";
            return;
        }

        if (IsSignatureMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 40 || area.Height < 20)
            {
                return;
            }

            PendingSignature = new CropSelection(pageIndex, area);
            IsSignatureMode = false;

            OnPropertyChanged(nameof(HasPendingSignature));
            OnPropertyChanged(nameof(PendingSignatureText));
            StatusText = "Zona marcada. Pulsa «Firmar» para elegir el certificado.";
            return;
        }

        if (IsRedactionMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 4 || area.Height < 4)
            {
                return;
            }

            PendingRedaction = new CropSelection(pageIndex, area);
            IsRedactionMode = false;

            OnPropertyChanged(nameof(HasPendingRedaction));
            OnPropertyChanged(nameof(PendingRedactionText));
            StatusText = "Zona marcada. Pulsa «Redactar» para borrar su contenido.";
            return;
        }

        if (IsFieldMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 8 || area.Height < 8)
            {
                return;
            }

            PendingField = new CropSelection(pageIndex, area);
            IsFieldMode = false;

            OnPropertyChanged(nameof(HasPendingField));
            OnPropertyChanged(nameof(PendingFieldText));
            StatusText = "Zona marcada. Pulsa «Crear campo» para definir el campo.";
            return;
        }

        if (IsSignatureStampMode)
        {
            _ = StampSignatureAtAsync(pageIndex, rect.X, rect.Y);
            return;
        }

        if (IsAreaSelectMode)
        {
            var area = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
            if (area.Width < 4 || area.Height < 4)
            {
                return;
            }

            PendingArea = new CropSelection(pageIndex, area);
            IsAreaSelectMode = false;

            OnPropertyChanged(nameof(HasPendingArea));
            OnPropertyChanged(nameof(PendingAreaText));
            OnPropertyChanged(nameof(MarkedArea));
            OnPropertyChanged(nameof(MarkedAreaPage));
            StatusText = "Selección hecha. Elige copiar, cortar, borrar, guardar como PDF o imprimir.";
            return;
        }

        var page = session.Pages[pageIndex];
        var drag = new PdfRect(rect.X, rect.Y, rect.Width, rect.Height);
        var crop = LabelSelection.Resolve(
            drag,
            _settings.ResolveLabelSize(),
            SnapCropToLabel,
            page.Width,
            page.Height);

        if (crop.IsEmpty)
        {
            return;
        }

        PendingCrop = new CropSelection(pageIndex, crop);
        IsSelectionMode = false;

        OnPropertyChanged(nameof(HasPendingCrop));
        OnPropertyChanged(nameof(PendingCropText));
    }

    public bool HasPendingRedaction => PendingRedaction is not null;

    public bool HasPendingField => PendingField is not null;

    public bool HasPendingSignature => PendingSignature is not null;

    public bool HasPendingText => PendingText is not null;

    public bool HasPendingCover => PendingCover is not null;

    public string PendingTextText => PendingText is not { } pending
        ? string.Empty
        : $"Página {pending.PageIndex + 1}: texto en un recuadro de {pending.Rect.Width:0} × {pending.Rect.Height:0} pt.";

    public string PendingCoverText => PendingCover is not { } pending
        ? string.Empty
        : $"Página {pending.PageIndex + 1}: se tapará un recuadro de {pending.Rect.Width:0} × {pending.Rect.Height:0} pt.";

    [RelayCommand]
    private void ClearText()
    {
        PendingText = null;
        OnPropertyChanged(nameof(HasPendingText));
        OnPropertyChanged(nameof(PendingTextText));
    }

    [RelayCommand]
    private void ClearCover()
    {
        PendingCover = null;
        OnPropertyChanged(nameof(HasPendingCover));
        OnPropertyChanged(nameof(PendingCoverText));
    }

    /// <summary>Pide el texto y lo escribe dentro del recuadro marcado.</summary>
    [RelayCommand]
    private Task CreateText()
    {
        var pending = PendingText;
        if (pending is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new TextEditDialog
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        var lineas = dialog.TypedText.Split('\n');
        var tamano = dialog.TextSize;
        var rojo = dialog.Red;
        var verde = dialog.Green;
        var azul = dialog.Blue;
        var area = new EditArea(
            pending.PageIndex,
            pending.Rect.X,
            pending.Rect.Y,
            pending.Rect.X + pending.Rect.Width,
            pending.Rect.Y + pending.Rect.Height);

        ClearText();

        return ApplyEditAsync(
            content => PdfStamping.WriteText(content, area, lineas, tamano, rojo, verde, azul, _password),
            $"Texto escrito en la página {pending.PageIndex + 1}.",
            keepPage: pending.PageIndex + 1, onlyPage: pending.PageIndex);
    }

    /// <summary>Muestra qué firmas lleva el documento y si siguen siendo válidas.</summary>
    [RelayCommand]
    private void ValidateSignatures()
    {
        var content = _content;
        if (content is null)
        {
            StatusText = "Abre un documento para comprobar sus firmas.";
            return;
        }

        IReadOnlyList<PdfSignatureInfo> firmas;
        try
        {
            firmas = PdfSignatureReader.Read(content);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            StatusText = "No se pudieron leer las firmas de este documento.";
            return;
        }

        var dialog = new SignatureListDialog(firmas)
        {
            Owner = Application.Current?.MainWindow,
        };

        dialog.ShowDialog();

        StatusText = firmas.Count == 0
            ? "El documento no lleva firmas digitales."
            : $"Firmas: {firmas.Count}. {firmas[0].Summary}";
    }

    /// <summary>Mueve la imagen que hay en el punto indicado, en coordenadas de pantalla de la página.</summary>
    public Task MoveImageAsync(int pageIndex, double x, double y, double offsetX, double offsetY)
    {
        return ApplyEditAsync(
            content =>
            {
                var indice = PdfStamping.MoveImage(
                    content, pageIndex, x, y, offsetX, offsetY, out var resultado, _password);

                return indice < 0 ? content : resultado;
            },
            $"Imagen movida en la página {pageIndex + 1}.",
            keepPage: pageIndex + 1, onlyPage: pageIndex);
    }

    /// <summary>Tapa con blanco el recuadro marcado, sin borrar lo que hay debajo.</summary>
    [RelayCommand]
    private Task ApplyCover()    {
        var pending = PendingCover;
        if (pending is null)
        {
            return Task.CompletedTask;
        }

        var area = new EditArea(
            pending.PageIndex,
            pending.Rect.X,
            pending.Rect.Y,
            pending.Rect.X + pending.Rect.Width,
            pending.Rect.Y + pending.Rect.Height);

        ClearCover();

        return ApplyEditAsync(
            content => PdfStamping.Cover(content, area, password: _password),
            $"Recuadro tapado en la página {pending.PageIndex + 1}. Escribe encima con «Texto».",
            keepPage: pending.PageIndex + 1);
    }

    public string PendingSignatureText => PendingSignature is not { } pending
        ? string.Empty
        : $"Página {pending.PageIndex + 1}: firma de {pending.Rect.Width:0} × {pending.Rect.Height:0} pt.";

    [RelayCommand]
    private void ClearSignature()
    {
        PendingSignature = null;
        OnPropertyChanged(nameof(HasPendingSignature));
        OnPropertyChanged(nameof(PendingSignatureText));
    }

    /// <summary>Pide el certificado y firma el documento en la zona marcada.</summary>
    [RelayCommand]
    private async Task ApplySignature()
    {
        var pending = PendingSignature;
        if (pending is null)
        {
            return;
        }

        var dialog = new CertificateDialog
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true || dialog.Certificate is not { } certificate)
        {
            return;
        }

        var nombre = PdfDigitalSigner.GetHolderName(certificate);
        var motivo = dialog.Reason;
        var lugar = dialog.Location;
        var sello = dialog.TimestampUrl;

        using (certificate)
        {
            PendingSignature = null;
            OnPropertyChanged(nameof(HasPendingSignature));
            OnPropertyChanged(nameof(PendingSignatureText));

            await ApplyEditAsync(
                content => PdfDigitalSigner.Sign(
                    content,
                    certificate,
                    pending.PageIndex,
                    new PdfSignRectangle(
                        pending.Rect.X,
                        pending.Rect.Y,
                        pending.Rect.Width,
                        pending.Rect.Height),
                    new PdfSignatureDetails { Reason = motivo, Location = lugar, TimestampUrl = sello }),
                $"Documento firmado con el certificado de «{nombre}». Cualquier cambio posterior anulará la firma.",
                keepPage: pending.PageIndex + 1, onlyPage: pending.PageIndex).ConfigureAwait(true);
        }
    }

    public string PendingFieldText => PendingField is not { } pending
        ? string.Empty
        : $"Página {pending.PageIndex + 1}: campo de {pending.Rect.Width:0} × {pending.Rect.Height:0} pt.";

    [RelayCommand]
    private void ClearField()
    {
        PendingField = null;
        OnPropertyChanged(nameof(HasPendingField));
        OnPropertyChanged(nameof(PendingFieldText));
    }

    /// <summary>Abre el diálogo y escribe el campo en la zona marcada.</summary>
    [RelayCommand]
    private Task CreateField()
    {
        var pending = PendingField;
        if (pending is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new FieldDialog(
            pending.Rect.Width,
            pending.Rect.Height,
            $"campo{CurrentPage}")
        {
            Owner = Application.Current?.MainWindow,
        };

        if (dialog.ShowDialog() != true)
        {
            return Task.CompletedTask;
        }

        var definiciones = dialog.BuildFields(
            pending.Rect.X,
            pending.Rect.Y,
            pending.Rect.Width,
            pending.Rect.Height);

        ClearField();

        return ApplyEditAsync(
            content => PdfFormBuilder.AddFields(content, pending.PageIndex, definiciones, _password),
            definiciones.Count == 1
                ? $"Campo «{definiciones[0].Name}» creado en la página {pending.PageIndex + 1}."
                : $"{definiciones.Count} campos creados en la página {pending.PageIndex + 1}.",
            keepPage: pending.PageIndex + 1, onlyPage: pending.PageIndex);
    }


    public string PendingRedactionText => PendingRedaction is not { } pending
        ? string.Empty
        : $"Página {pending.PageIndex + 1}: se borrará el contenido de un recuadro de " +
          $"{pending.Rect.Width:0} × {pending.Rect.Height:0} pt.";

    [RelayCommand]
    private void ClearRedaction()
    {
        PendingRedaction = null;
        OnPropertyChanged(nameof(HasPendingRedaction));
        OnPropertyChanged(nameof(PendingRedactionText));
    }

    [RelayCommand]
    private Task ApplyRedaction()
    {
        var pending = PendingRedaction;
        if (pending is null)
        {
            return Task.CompletedTask;
        }

        // La zona se marca con el origen arriba; RedactionArea trabaja en
        // coordenadas PDF (cero abajo), así que se invierte la Y. Antes se pasaba
        // tal cual y redactar arriba borraba abajo (y al revés).
        var alto = GetPageHeightPoints(pending.PageIndex);
        if (alto <= 0)
        {
            ClearRedaction();
            StatusText = "No se pudo redactar: la página ya no existe.";
            return Task.CompletedTask;
        }

        var area = new RedactionArea(
            pending.PageIndex,
            pending.Rect.X,
            alto - (pending.Rect.Y + pending.Rect.Height),
            pending.Rect.X + pending.Rect.Width,
            alto - pending.Rect.Y);

        ClearRedaction();

        return ApplyEditAsync(
            content =>
            {
                PdfStamping.Redact(content, [area], out var result, _password);
                return result;
            },
            $"Contenido redactado en la página {pending.PageIndex + 1}.",
            keepPage: pending.PageIndex + 1, onlyPage: pending.PageIndex);
    }

    public bool HasPendingCrop => PendingCrop is not null;

    public string PendingCropText
    {
        get
        {
            if (PendingCrop is not { } pending)
            {
                return string.Empty;
            }

            var inches = $"{(pending.Rect.Width / 72):0.##} × {(pending.Rect.Height / 72):0.##} in";
            return $"Zona de la página {pending.PageIndex + 1}: {pending.Rect.Width:0} × {pending.Rect.Height:0} pt ({inches})";
        }
    }

    public bool HasPendingArea => PendingArea is not null;

    public string PendingAreaText
    {
        get
        {
            if (PendingArea is not { } pending)
            {
                return string.Empty;
            }

            var inches = $"{(pending.Rect.Width / 72):0.##} × {(pending.Rect.Height / 72):0.##} in";
            return $"Selección de la página {pending.PageIndex + 1}: {pending.Rect.Width:0} × {pending.Rect.Height:0} pt ({inches})";
        }
    }

    [RelayCommand]
    private void ClearArea()
    {
        PendingArea = null;
        OnPropertyChanged(nameof(HasPendingArea));
        OnPropertyChanged(nameof(PendingAreaText));
        OnPropertyChanged(nameof(MarkedArea));
        OnPropertyChanged(nameof(MarkedAreaPage));

        // Escape también cancela la colocación de la firma estampada.
        if (IsSignatureStampMode)
        {
            _selloPendiente = null;
            IsSignatureStampMode = false;
            StatusText = "Colocación de la firma cancelada.";
        }
    }

    /// <summary>Copia la selección al recorte, para poder imprimirla o guardarla como PDF.</summary>
    public void UsarSeleccionComoRecorte()
    {
        if (PendingArea is { } area)
        {
            PendingCrop = area;
            OnPropertyChanged(nameof(HasPendingCrop));
            OnPropertyChanged(nameof(PendingCropText));
        }
    }

    /// <summary>
    /// Recorta la página de verdad: la hoja queda del tamaño de la zona marcada y el resto del
    /// documento no se toca.
    /// </summary>
    [RelayCommand]
    private Task CropPageToSelection()
    {
        var pending = PendingArea ?? PendingCrop;
        if (pending is null || _content is null)
        {
            StatusText = "Marca primero la zona con la que quieres recortar la página.";
            return Task.CompletedTask;
        }

        var pagina = pending.PageIndex;

        ClearArea();
        ClearCrop();

        return ApplyEditAsync(
            content =>
            {
                using var documento = PdfiumDocument.Load(content, _password);
                using var hoja = documento.LoadPage(pagina);

                // La zona viene en coordenadas de pantalla; el recorte trabaja en las del PDF.
                var (x1, y1) = hoja.ViewToPdf(pending.Rect.X, pending.Rect.Y + pending.Rect.Height);
                var (x2, y2) = hoja.ViewToPdf(pending.Rect.X + pending.Rect.Width, pending.Rect.Y);

                return PdfPageOperations.CropPage(
                    content,
                    pagina,
                    Math.Min(x1, x2),
                    Math.Min(y1, y2),
                    Math.Max(x1, x2),
                    Math.Max(y1, y2),
                    _password);
            },
            $"Página {pagina + 1} recortada a la zona marcada. Guarda para conservarlo.",
            keepPage: pagina + 1,
            onlyPage: pagina);
    }

    /// <summary>Copia la zona marcada al portapapeles como imagen, para pegarla aquí o fuera.</summary>
    [RelayCommand]
    private async Task CopyArea()
    {
        var pending = PendingArea ?? PendingCrop;
        if (_content is null || pending is null)
        {
            StatusText = "Marca primero una zona con «Marcar zona».";
            return;
        }

        try
        {
            var png = await Task.Run(() => RenderAreaPng(pending)).ConfigureAwait(true);

            Clipboard.SetImage(PngImage.FromBytes(png));
            StatusText = "Zona copiada al portapapeles. Ya puedes pegarla aquí o en otro programa.";
        }
        catch (Exception exception) when (exception is PdfiumException or System.Runtime.InteropServices.COMException)
        {
            StatusText = $"No se pudo copiar la zona: {exception.Message}";
        }
    }

    /// <summary>
    /// Mueve el bloque de la zona marcada: todo el contenido y las anotaciones que caben
    /// dentro se desplazan a la vez. La zona se queda en el sitio nuevo, así se puede
    /// seguir arrastrando.
    /// </summary>
    public async Task MoveAreaAsync(double offsetX, double offsetY)
    {
        var pending = PendingArea;
        if (pending is null || _content is null)
        {
            return;
        }

        var pagina = pending.PageIndex;
        var rect = pending.Rect;

        await ApplyEditAsync(
            content =>
            {
                var (pdf, movidos) = PdfStamping.MoveArea(
                    content,
                    pagina,
                    rect.X,
                    rect.Y,
                    rect.X + rect.Width,
                    rect.Y + rect.Height,
                    offsetX,
                    offsetY,
                    _password);

                return movidos == 0 ? content : pdf;
            },
            $"Zona movida {offsetX:0} × {offsetY:0} pt en la página {pagina + 1}. Guarda para conservarlo.",
            keepPage: pagina + 1,
            onlyPage: pagina).ConfigureAwait(true);

        // La marca sigue al bloque para poder seguir arrastrando.
        PendingArea = new CropSelection(
            pagina,
            new PdfRect(rect.X + offsetX, rect.Y + offsetY, rect.Width, rect.Height));

        OnPropertyChanged(nameof(PendingAreaText));
        OnPropertyChanged(nameof(MarkedArea));
        OnPropertyChanged(nameof(MarkedAreaPage));
    }

    /// <summary>Zona marcada para el visor, en puntos PDF y con el cero arriba a la izquierda.</summary>
    public Rect MarkedArea => PendingArea is { } area
        ? new Rect(area.Rect.X, area.Rect.Y, area.Rect.Width, area.Rect.Height)
        : Rect.Empty;

    /// <summary>Página de la zona marcada. -1 si no hay ninguna.</summary>
    public int MarkedAreaPage => PendingArea?.PageIndex ?? -1;

    /// <summary>Copia la zona y borra lo que hay dentro.</summary>
    [RelayCommand]
    private async Task CutArea()    {
        if ((PendingArea ?? PendingCrop) is null)
        {
            StatusText = "Marca primero una zona con «Marcar zona».";
            return;
        }

        await CopyArea().ConfigureAwait(true);
        await DeleteArea().ConfigureAwait(true);
    }

    /// <summary>Borra todo lo que hay dentro de la zona marcada.</summary>
    [RelayCommand]
    private Task DeleteArea()
    {
        var pending = PendingArea ?? PendingCrop;
        if (pending is null || _content is null)
        {
            StatusText = "Marca primero una zona con «Marcar zona».";
            return Task.CompletedTask;
        }

        var rect = pending.Rect;
        var pagina = pending.PageIndex;
        ClearArea();
        ClearCrop();

        return ApplyEditAsync(
            content =>
            {
                var (pdf, quitados) = PdfStamping.RemoveArea(
                    content,
                    pagina,
                    rect.X,
                    rect.Y,
                    rect.X + rect.Width,
                    rect.Y + rect.Height,
                    _password);

                return quitados == 0 ? content : pdf;
            },
            $"Zona borrada en la página {pagina + 1}. Guarda para conservarlo.",
            keepPage: pagina + 1,
            onlyPage: pagina);
    }

    /// <summary>Pega en la página actual la imagen que haya en el portapapeles.</summary>
    [RelayCommand]
    private async Task PasteClipboard()
    {
        var session = Session;
        if (session is null || _content is null)
        {
            return;
        }

        BitmapSource? imagen = null;
        try
        {
            if (Clipboard.ContainsImage())
            {
                imagen = Clipboard.GetImage();
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            imagen = null;
        }

        if (imagen is null)
        {
            StatusText = "El portapapeles no tiene ninguna imagen que pegar.";
            return;
        }

        var codificador = new PngBitmapEncoder();
        codificador.Frames.Add(BitmapFrame.Create(imagen));

        byte[] png;
        using (var salida = new MemoryStream())
        {
            codificador.Save(salida);
            png = salida.ToArray();
        }

        var pageIndex = CurrentPage - 1;
        var page = session.Pages[pageIndex];

        var (pixelWidth, pixelHeight) = PdfImageStamper.MeasureImage(png);
        var ratio = pixelHeight > 0 ? pixelWidth / pixelHeight : 1;
        var width = page.Width * 0.5;
        var height = width / Math.Max(0.01, ratio);

        if (height > page.Height * 0.9)
        {
            height = page.Height * 0.9;
            width = height * ratio;
        }

        var left = (page.Width - width) / 2;
        var bottom = (page.Height - height) / 2;

        await ApplyEditAsync(
            content => PdfImageStamper.AddImage(content, pageIndex, png, left, bottom, width, height, _password),
            $"Pegado en la página {CurrentPage}.").ConfigureAwait(true);
    }

    /// <summary>Imagen PNG de una zona de la página, para el portapapeles.</summary>
    private byte[] RenderAreaPng(CropSelection area)
    {
        using var document = PdfiumDocument.Load(_content!, _password);

        return LabelRasterizer.RenderRegionPng(
            document,
            new LabelCandidate
            {
                PageIndex = area.PageIndex,
                CropRect = area.Rect,
                InkRect = area.Rect,
                Kind = LabelDetectionKind.Content,
                Confidence = 1,
                InkCoverage = 1,
            },
            200);
    }

    [RelayCommand]
    private void ClearCrop()
    {
        PendingCrop = null;
        OnPropertyChanged(nameof(HasPendingCrop));
        OnPropertyChanged(nameof(PendingCropText));
    }

    private LabelCandidate? BuildCropCandidate()
    {
        if (PendingCrop is not { } pending)
        {
            return null;
        }

        return new LabelCandidate
        {
            PageIndex = pending.PageIndex,
            CropRect = pending.Rect,
            InkRect = pending.Rect,
            Kind = LabelDetectionKind.Content,
            Confidence = 1,
            InkCoverage = 1,
        };
    }

    [RelayCommand]
    private async Task PrintCrop()
    {
        var content = _content;
        var candidate = BuildCropCandidate();
        if (content is null || candidate is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var size = _settings.ResolveLabelSize();
            var pdf = LabelExtractor.CreateDocument(
                content,
                [candidate],
                new LabelExportOptions { LabelSize = size });

            // Se pregunta siempre: impresora, copias y detalles de la impresora. La de
            // etiquetas guardada solo viene ya elegida para no buscarla cada vez.
            var dialog = new System.Windows.Controls.PrintDialog();
            if (!string.IsNullOrWhiteSpace(_settings.LabelPrinter))
            {
                try
                {
                    using var server = new System.Printing.LocalPrintServer();
                    dialog.PrintQueue = server.GetPrintQueue(_settings.LabelPrinter);
                }
                catch (Exception exception) when (exception is System.Printing.PrintQueueException or InvalidOperationException)
                {
                    // La impresora guardada ya no existe: se ofrece la predeterminada.
                }
            }

            if (dialog.ShowDialog() != true)
            {
                StatusText = "Impresión cancelada.";
                return;
            }

            var cola = dialog.PrintQueue;
            var ticket = dialog.PrintTicket is { } elegido ? PdfPrinter.TicketForLabel(elegido, size) : null;

            var result = await Task.Run(() => PdfPrinter.Print(
                pdf,
                new PrintOptions
                {
                    PrinterName = cola?.FullName,
                    Ticket = ticket,
                    LabelSize = size,
                    DocumentName = $"{Path.GetFileNameWithoutExtension(DocumentName)} — zona",
                })).ConfigureAwait(true);

            StatusText = result.Message;
            if (result.Success)
            {
                ClearCrop();
            }
        }
        catch (PdfiumException exception)
        {
            StatusText = $"No se pudo preparar la impresión: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveCrop()
    {
        var content = _content;
        var candidate = BuildCropCandidate();
        if (content is null || candidate is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar la zona seleccionada",
            Filter = "Documento PDF (*.pdf)|*.pdf",
            FileName = $"{Path.GetFileNameWithoutExtension(DocumentName)}-zona-{candidate.PageIndex + 1:000}.pdf",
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
                content,
                [candidate],
                new LabelExportOptions { LabelSize = _settings.ResolveLabelSize(), Password = _password });

            await File.WriteAllBytesAsync(dialog.FileName, pdf).ConfigureAwait(true);
            StatusText = $"Guardado: {dialog.FileName}";
            ClearCrop();
        }
        catch (Exception exception) when (exception is IOException or PdfiumException)
        {
            StatusText = $"No se pudo guardar: {exception.Message}";
        }
    }

    /// <summary>
    /// Busca las etiquetas 4×6 del documento y deja solo esas páginas, recortadas:
    /// una página por etiqueta. El resto de páginas se descarta.
    /// </summary>
    [RelayCommand]
    private async Task ExtraerEtiquetas()
    {
        var content = _content;
        if (content is null)
        {
            return;
        }

        var size = _settings.ResolveLabelSize();

        List<LabelCandidate> labels;
        try
        {
            StatusText = "Buscando etiquetas 4×6…";

            labels = await Task.Run(() =>
            {
                using var document = PdfiumDocument.Load(content, _password);
                return LabelDetector
                    .Order(LabelDetector.DetectDocument(
                        document,
                        new LabelDetectionOptions { LabelSize = size },
                        cancellationToken: CancellationToken.None))
                    .ToList();
            }).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is PdfiumException or IOException)
        {
            StatusText = $"No se pudo leer el documento: {exception.Message}";
            return;
        }

        if (labels.Count == 0)
        {
            StatusText = "No se han encontrado etiquetas 4×6 en este documento.";
            return;
        }

        var answer = MessageBox.Show(
            Application.Current?.MainWindow!,
            labels.Count == 1
                ? "Hay 1 etiqueta 4×6. Se quedará un documento con esa única página recortada y se quitarán las demás.\n\n¿Continuar?"
                : $"Hay {labels.Count} etiquetas 4×6. Se quedará un documento con esas {labels.Count} páginas recortadas y se quitarán las demás.\n\n¿Continuar?",
            "Solo las etiquetas",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.OK)
        {
            StatusText = string.Empty;
            return;
        }

        await ApplyEditAsync(
            bytes => LabelExtractor.CreateDocument(
                bytes,
                labels,
                new LabelExportOptions { LabelSize = size, RotateToFitLabel = true, Password = _password }),
            labels.Count == 1
                ? "1 etiqueta extraída; el resto de páginas fuera."
                : $"{labels.Count} etiquetas extraídas; el resto de páginas fuera.").ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task CopyCrop()
    {
        var content = _content;
        var candidate = BuildCropCandidate();
        if (content is null || candidate is null)
        {
            return;
        }

        try
        {
            var png = await Task.Run(() =>
            {
                using var document = PdfiumDocument.Load(content, _password);
                return LabelRasterizer.RenderRegionPng(document, candidate, 200);
            }).ConfigureAwait(true);

            Clipboard.SetImage(PngImage.FromBytes(png));
            StatusText = "Zona copiada al portapapeles.";
        }
        catch (Exception exception) when (exception is PdfiumException or System.Runtime.InteropServices.COMException)
        {
            StatusText = $"No se pudo copiar: {exception.Message}";
        }
    }

    public void Dispose()
    {
        Session?.Dispose();
        Session = null;
    }
}

/// <summary>Elemento de la lista de páginas.</summary>
public sealed class PdfPageItem(PdfDocumentSession session, int index) : ObservableObject
{
    private PdfDocumentSession _session = session;

    /// <summary>
    /// Sesión del documento. Al editar se cambia sin tocar la lista de páginas: si se quitara y
    /// volviera a añadir, el visor reconstruiría todo y la pantalla parpadearía en cada cambio.
    /// </summary>
    public PdfDocumentSession Session
    {
        get => _session;
        set => SetProperty(ref _session, value);
    }

    public int Index { get; } = index;

    public string Number => (Index + 1).ToString(CultureInfo.CurrentCulture);

    /// <summary>Nombre que anuncia el lector de pantalla al llegar a la página.</summary>
    public string PageAccessibleName => $"Página {Number}";
}

/// <summary>Zona seleccionada sobre una página, pendiente de imprimir o guardar.</summary>
public sealed record CropSelection(int PageIndex, PdfRect Rect);

/// <summary>
/// Secciones de la ventana. Cada una agrupa sus herramientas en la barra de debajo, como las
/// pestañas de un editor: primero se lee, y cuando hace falta se pasa a editar.
/// </summary>
public enum AppSection
{
    /// <summary>Leer: lo que se usa el 90 % del tiempo.</summary>
    View,

    /// <summary>Editar el contenido: imágenes, agua, numeración, campos, firma.</summary>
    Edit,

    /// <summary>Comentar: resaltados, notas y trazos.</summary>
    Comment,

    /// <summary>Páginas: girar, mover, recortar.</summary>
    Page,

    /// <summary>Proteger: contraseña y redacción.</summary>
    Protect,

    /// <summary>Convertir: comprimir, OCR, exportar.</summary>
    Convert,

    /// <summary>Nube: impresión remota y etiquetas.</summary>
    Cloud,
}
