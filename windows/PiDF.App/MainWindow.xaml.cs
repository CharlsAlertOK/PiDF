using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PiDF.App.Cloud;
using PiDF.App.Settings;
using PiDF.App.Shell;
using PiDF.App.ViewModels;
using PiDF.App.Views;
using PiDF.App.Controls;
using PiDF.Pdfium;
using PiDF.Printing;
using Ui = Wpf.Ui.Controls;

namespace PiDF.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Los recursos se liberan en el evento Closed de la ventana de WPF.")]
public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const double PageSpacing = 16;
    private bool _updatingFromScroll;
    private double _offsetGuardado;
    private readonly CloudViewModel _cloud;
    private TrayIcon? _tray;
    private CloudWindow? _cloudWindow;
    private bool _exiting;
    private bool _avisoBandejaMostrado;
    private WindowState _windowStateBeforeHiding = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();

        // La cuenta y el servidor viven con la ventana, aunque esté oculta en la bandeja.
        _cloud = new CloudViewModel(AppSettings.Load());

        var viewModel = new MainViewModel(Dispatcher, _cloud);
        viewModel.ScrollToPageRequested += ScrollToPage;
        viewModel.EditViewRestoreRequested += RestoreEditView;
        viewModel.FitWidthRequested += ApplyFitWidth;
        viewModel.LabelsRequested += OpenLabelAssistant;
        viewModel.PrintRequested += PrintCurrentDocument;
        viewModel.CloudRequested += OpenCloud;
        viewModel.AccountRequested += OpenAccount;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DataContext = viewModel;

        this.ClampToWorkArea();

        CreateTray();

        Loaded += OnLoaded;
        Closing += OnClosing;

        // Un clic en cualquier sitio de la ventana comprime el panel de la nota.
        PreviewMouseDown += OnWindowPreviewMouseDown;
        Closed += (_, _) =>
        {
            _cloud.Dispose();
            viewModel.Dispose();
            _tray?.Dispose();
            _tray = null;
        };
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>
    /// Icono para un elemento de menú. Se dibuja como texto con la fuente de iconos: los menús
    /// desplegables viven fuera de la ventana y no heredan los estilos del tema.
    /// </summary>
    private static TextBlock Icono(Ui.SymbolRegular simbolo)
        => new()
        {
            Text = char.ConvertFromUtf32((int)simbolo),
            FontFamily = IconFont,
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };

    private static readonly System.Windows.Media.FontFamily IconFont = new(
        new Uri("pack://application:,,,/Wpf.Ui;component/Resources/Fonts/"),
        "./#FluentSystemIcons-Regular");


    // --- Bandeja del sistema --------------------------------------------------

    private void CreateTray()
    {
        try
        {
            _tray = new TrayIcon("πDF — impresión remota");
            _tray.OpenRequested += (_, _) => MostrarVentana();
            _tray.AccountRequested += (_, _) => MostrarCuenta();
            _tray.SharePrintersRequested += (_, _) => MostrarCuenta();
            _tray.ToggleServerRequested += (_, _) => ToggleCloudServer();
            _tray.ExitRequested += (_, _) => SalirDeVerdad();

            _cloud.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName is nameof(CloudViewModel.IsServerRunning)
                    or nameof(CloudViewModel.HasProblem)
                    or nameof(CloudViewModel.ServerText)
                    or nameof(CloudViewModel.IsSignedIn)
                    or nameof(CloudViewModel.AccountText))
                {
                    UpdateTray();
                }
            };

            UpdateTray();
        }
        catch (Exception exception)
        {
            // Sin bandeja la app sigue funcionando; solo se pierde el segundo plano.
            _tray = null;
            ViewModel.StatusText = $"Bandeja no disponible: {exception.Message}";
        }
    }

    private void UpdateTray()
    {
        if (_tray is null)
        {
            return;
        }

        var estado = _cloud switch
        {
            { HasProblem: true } => TrayState.Problem,
            { IsServerRunning: true } => TrayState.Running,
            _ => TrayState.Stopped,
        };

        _tray.SetState(estado, _cloud.ServerText);
        _tray.SetSession(_cloud.IsSignedIn, _cloud.Email);
    }

    /// <summary>Ventana «Cuenta» desde la bandeja: se abre y se trae al frente.</summary>
    private void MostrarCuenta()
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            MostrarVentana();
            OpenAccount();
        }));

    private void ToggleCloudServer()
    {
        if (!_cloud.IsSignedIn)
        {
            MostrarVentana();
            _cloud.Status = "Inicia sesión para usar el servidor de impresión.";
            return;
        }

        if (_cloud.IsServerRunning)
        {
            _cloud.StopServerIfRunning();
        }
        else
        {
            _cloud.StartServerIfNeeded();
        }
    }

    private void MostrarVentana()
    {
        Show();
        WindowState = _windowStateBeforeHiding == WindowState.Minimized ? WindowState.Normal : _windowStateBeforeHiding;
        Activate();
    }

    private void SalirDeVerdad()
    {
        _exiting = true;
        _tray?.Dispose();
        _tray = null;
        Application.Current.Shutdown();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exiting || _tray is null)
        {
            _exiting = true;
            return;
        }

        // Al cerrar, πDF se queda en la bandeja para que el servidor de impresión siga
        // funcionando: es lo que espera quien reparte documentos desde el móvil. Se sale
        // de verdad con «Salir» en el menú del icono.
        e.Cancel = true;
        _windowStateBeforeHiding = WindowState;
        Hide();

        if (!_avisoBandejaMostrado)
        {
            _avisoBandejaMostrado = true;
            _tray.Notify(
                "πDF sigue en marcha",
                _cloud.IsServerRunning
                    ? "El servidor de impresión continúa activo. Se cierra del todo con «Salir» en el icono de la bandeja."
                    : "πDF se queda en la bandeja. Ábrelo con doble clic en el icono; se cierra del todo con «Salir».");
        }
    }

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

        // Arranque automático del servidor de impresión (si estaba activado).
        await _cloud.StartAutomaticallyAsync();
        UpdateTray();

        var enBandeja = App.StartupFiles.Any(argument => string.Equals(argument, "--tray", StringComparison.OrdinalIgnoreCase));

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

        if (enBandeja)
        {
            Hide();
            _tray?.Notify("πDF en la bandeja", "El servidor de impresión está listo. Abre πDF desde el icono.");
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

    private async void OnPageInkRequested(object? sender, PageInkEventArgs e)
    {
        var tipo = ViewModel.CurrentAnnotationKind;
        var alto = ViewModel.GetPageHeightPoints(e.PageIndex);

        if (tipo is not (PiDF.Annotations.AnnotationKind.Ink or PiDF.Annotations.AnnotationKind.Arrow)
            || alto <= 0
            || e.Points.Count < 2)
        {
            ViewModel.StatusText = tipo is null
                ? "No hay ninguna herramienta de dibujo activa."
                : $"No se puede dibujar aquí (herramienta {tipo}, puntos {e.Points.Count}).";

            return;
        }

        // La vista mide desde arriba y en DIP; el PDF, en puntos y desde abajo.
        var zoom = ViewModel.Zoom <= 0 ? 1 : ViewModel.Zoom;
        var puntos = e.Points
            .Select(p => new PiDF.Annotations.AnnotationPoint(p.X / zoom, alto - (p.Y / zoom)))
            .ToList();

        // La herramienta se queda activa: se pueden dibujar varios trazos seguidos.
        await ViewModel.AddStrokeAnnotationAsync(e.PageIndex, tipo.Value, puntos);
    }

    private async void OnPageAnnotationRequested(object? sender, PageSelectionEventArgs e)
    {
        var tipo = ViewModel.CurrentAnnotationKind;
        var alto = ViewModel.GetPageHeightPoints(e.PageIndex);

        if (tipo is null || alto <= 0)
        {
            return;
        }

        string? contents = null;
        if (tipo == PiDF.Annotations.AnnotationKind.Note)
        {
            var dialogo = new TextPromptDialog(
                "Nueva nota",
                "Escribe el comentario. Se guardará con tu usuario y la fecha, y lo verá quien abra el PDF.",
                string.Empty)
            {
                Owner = this,
            };

            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            contents = dialogo.Text;
        }

        // La vista mide desde arriba y el PDF desde abajo: hay que darle la vuelta.
        var rect = PiDF.Annotations.AnnotationRect.FromPoints(
            e.X,
            alto - (e.Y + e.Height),
            e.X + e.Width,
            alto - e.Y);

        // La herramienta se queda activa para poder marcar varias zonas seguidas;
        // se apaga volviendo a pulsar su botón. En las notas sí se apaga, porque cada
        // una abre su propio diálogo.
        if (tipo == PiDF.Annotations.AnnotationKind.Note)
        {
            ViewModel.ClearAnnotationTool();
        }

        await ViewModel.AddAnnotationAsync(e.PageIndex, tipo.Value, rect, contents);
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // El ancho útil del visor no está listo hasta que termina el diseño de la ventana:
        // hay que esperar un turno o el ajuste se calcula con el tamaño anterior.
        QueueViewportResize();
    }

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e) => QueueViewportResize();

    private void QueueViewportResize()
        => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            ViewModel.ViewportWidth = Viewport.ViewportWidth;
            ViewModel.OnViewportResized();
        }));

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
        if (session is null)
        {
            return;
        }

        // Se recuerda dónde está el usuario para devolverlo ahí después de cualquier edición.
        _offsetGuardado = Viewport.VerticalOffset;

        if (_updatingFromScroll)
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

        // Con las páginas virtualizadas el alto total puede tardar un turno en estar listo y
        // el primer desplazamiento se queda corto. Se repite cuando el diseño ya lo sabe.
        Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded,
            new Action(() => Viewport.ScrollToVerticalOffset(offset)));
    }

    /// <summary>Después de editar, la vista vuelve exactamente al punto donde estaba.</summary>
    private void RestoreEditView()
        => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            Viewport.ScrollToVerticalOffset(_offsetGuardado);
        }));

    private void OpenLabelAssistant()
    {
        var content = ViewModel.Content;
        if (content is null)
        {
            ViewModel.StatusText = "Abre un PDF antes de usar el asistente de etiquetas.";
            return;
        }

        var settings = AppSettings.Load();
        var window = new LabelAssistantWindow(content, ViewModel.DocumentName, settings, ViewModel.Password)
        {
            Owner = this,
        };

        window.ShowDialog();
    }

    /// <summary>El usuario arrastró dentro de la zona marcada: se mueve el bloque entero.</summary>
    private async void OnPageMarkedAreaMoveRequested(object? sender, PageAreaMoveEventArgs e)
    {
        await ViewModel.MoveAreaAsync(e.OffsetX, e.OffsetY);
    }

    private void OnPageSelectionCompleted(object? sender, PageSelectionEventArgs e)
    {        ViewModel.SetCropSelection(e.PageIndex, e.ToRect());

        // Al soltar un marco de selección se ofrecen las acciones, como en un editor de imagen.
        if (ViewModel.HasPendingArea)
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Input,
                new Action(() => MostrarMenuDeSeleccion(sender as UIElement)));
        }
    }

    /// <summary>Clic derecho sobre una herramienta: las opciones que le corresponden.</summary>
    private void OnToolMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string nombre }
            || !Enum.TryParse<PiDF.Annotations.AnnotationKind>(nombre, out var kind))
        {
            return;
        }

        // Se activa esa herramienta para que las opciones sean las suyas.
        switch (kind)
        {
            case PiDF.Annotations.AnnotationKind.Highlight:
                ViewModel.IsAnnotationHighlight = true;
                break;
            case PiDF.Annotations.AnnotationKind.Underline:
                ViewModel.IsAnnotationUnderline = true;
                break;
            case PiDF.Annotations.AnnotationKind.StrikeOut:
                ViewModel.IsAnnotationStrike = true;
                break;
            case PiDF.Annotations.AnnotationKind.Square:
                ViewModel.IsAnnotationBox = true;
                break;
            case PiDF.Annotations.AnnotationKind.Ink:
                ViewModel.IsAnnotationInk = true;
                break;
            default:
                return;
        }

        var menu = new ContextMenu
        {
            PlacementTarget = (UIElement)sender,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };

        var color = new MenuItem
        {
            Header = "Color…",
            Icon = Icono(Ui.SymbolRegular.Color24),
            Command = ViewModel.ElegirColorDeHerramientaCommand,
        };

        menu.Items.Add(color);

        var grosor = new MenuItem
        {
            Header = "Grosor",
            Icon = Icono(Ui.SymbolRegular.LineHorizontal124),
        };

        foreach (var ancho in new[] { 0.5, 1.0, 2.0, 3.0, 5.0, 8.0 })
        {
            var opcion = new MenuItem
            {
                Header = $"{ancho} pt",
                IsCheckable = true,
                IsChecked = Math.Abs(ViewModel.GrosorDeHerramienta - ancho) < 0.01,
            };

            opcion.Click += (_, _) => ViewModel.CambiarGrosorDeHerramienta(ancho);
            grosor.Items.Add(opcion);
        }

        menu.Items.Add(grosor);
        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>Qué se puede hacer con lo que el usuario acaba de seleccionar.</summary>
    private void MostrarMenuDeSeleccion(UIElement? origen)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = origen,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
        };

        void Anyadir(string titulo, Ui.SymbolRegular icono, Action accion)
        {
            var elemento = new MenuItem { Header = titulo, Icon = Icono(icono) };
            elemento.Click += (_, _) => accion();
            menu.Items.Add(elemento);
        }

        Anyadir("Copiar", Ui.SymbolRegular.Copy24, () => ViewModel.CopyAreaCommand.Execute(null));
        Anyadir("Cortar", Ui.SymbolRegular.Cut24, () => ViewModel.CutAreaCommand.Execute(null));
        Anyadir("Pegar aquí", Ui.SymbolRegular.ClipboardPaste24, () => ViewModel.PasteClipboardCommand.Execute(null));

        menu.Items.Add(new Separator());

        Anyadir(
            "Borrar lo que hay dentro",
            Ui.SymbolRegular.Eraser24,
            () => ViewModel.DeleteAreaCommand.Execute(null));

        Anyadir("Guardar la selección como PDF…", Ui.SymbolRegular.DocumentArrowDown24, () =>
        {
            ViewModel.UsarSeleccionComoRecorte();
            ViewModel.SaveCropCommand.Execute(null);
        });

        Anyadir("Imprimir la selección…", Ui.SymbolRegular.Print24, () =>
        {
            ViewModel.UsarSeleccionComoRecorte();
            ViewModel.PrintCropCommand.Execute(null);
        });

        menu.Items.Add(new Separator());

        Anyadir("Quitar la selección", Ui.SymbolRegular.Dismiss24, () => ViewModel.ClearAreaCommand.Execute(null));

        menu.IsOpen = true;
    }

    private async void OnPageImageMoveRequested(object? sender, PageImageMoveEventArgs e)
    {
        await ViewModel.MoveImageAsync(e.PageIndex, e.StartX, e.StartY, e.OffsetX, e.OffsetY);

        // Al terminar, la herramienta se apaga para no arrastrar sin querer.
        ViewModel.IsImageMoveMode = false;
    }

    private void OnPageObjectMoveRequested(object? sender, PageObjectEventArgs e)
        => _ = ViewModel.MoveHitAsync(e.PageIndex, e.StartX, e.StartY, e.OffsetX, e.OffsetY);

    private void OnPageObjectResizeRequested(object? sender, PageObjectResizeEventArgs e)
        => _ = ViewModel.ScaleObjectAtAsync(e.PageIndex, e.X, e.Y, e.FactorX, e.FactorY);

    private void OnPageTextMarkRequested(object? sender, PageTextMarkEventArgs e)
        => _ = ViewModel.MarkTextAsync(e.PageIndex, e.Boxes);

    private void OnPageClicked(object? sender, PageContextEventArgs e)
    {
        if (ViewModel.IsSignatureStampMode)
        {
            _ = ViewModel.StampSignatureAtAsync(e.PageIndex, e.X, e.Y);
        }
    }

    // --- Notas: la ventanita amarilla ------------------------------------------

    private int _notaPagina = -1;
    private int _notaIndice = -1;

    private void OnNoteOpenRequested(object? sender, PageNoteEventArgs e)
        => AbrirNota(sender as UIElement, e.PageIndex, e.AnnotationIndex, e.Text, e.Left, e.Top, editar: false);

    private async void OnNotePlaceRequested(object? sender, PageContextEventArgs e)
    {
        var origen = sender as UIElement;

        // La herramienta se apaga al colocar la nota: si no, el puntero sigue siendo un sobre
        // y acabas poniendo notas sin querer al arrastrar por la página.
        ViewModel.IsAnnotationNote = false;

        var indice = await ViewModel.AddNoteAtAsync(e.PageIndex, e.X, e.Y);

        if (indice < 0)
        {
            ViewModel.StatusText = "No se pudo crear la nota en ese punto.";
            return;
        }

        AbrirNota(origen, e.PageIndex, indice, string.Empty, e.Position.X, e.Position.Y, editar: true);
    }

    private void AbrirNota(
        UIElement? origen,
        int pageIndex,
        int annotationIndex,
        string texto,
        double left,
        double top,
        bool editar)
    {
        _notaPagina = pageIndex;
        _notaIndice = annotationIndex;

        NoteTextBox.Text = texto;
        NoteTextRead.Text = string.IsNullOrWhiteSpace(texto) ? "(Esta nota está vacía)" : texto;

        ModoLectura(!editar);

        // El panel sale siempre centrado en la ventana: si se centrara en la página podría
        // quedar fuera de la vista cuando la página es más alta que la pantalla.
        NotePopup.PlacementTarget = Viewport;
        NotePopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Center;

        // Se abre en el turno siguiente al clic: si se abre dentro del propio clic, el mismo
        // clic puede cerrarlo al instante.
        Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(() =>
            {
                NotePopup.IsOpen = true;

                if (editar)
                {
                    EntrarEnEdicion();
                }
            }));

        ViewModel.StatusText = editar
            ? "Nota nueva: escribe y pulsa el disco para guardarla."
            : $"Nota de la página {pageIndex + 1}.";
    }

    /// <summary>Enseña el texto para leerlo o el cuadro para escribirlo.</summary>
    private void ModoLectura(bool lectura)
    {
        NoteReadBox.Visibility = lectura ? Visibility.Visible : Visibility.Collapsed;
        NoteTextBox.Visibility = lectura ? Visibility.Collapsed : Visibility.Visible;
        NoteEditButton.IsEnabled = lectura;
    }

    private void EntrarEnEdicion()
    {
        ModoLectura(false);
        NoteTextBox.Focus();
        NoteTextBox.CaretIndex = NoteTextBox.Text.Length;
    }

    private void OnNoteEdit(object sender, RoutedEventArgs e) => EntrarEnEdicion();

    private async void OnNoteSave(object sender, RoutedEventArgs e)
    {
        if (_notaIndice < 0)
        {
            ViewModel.StatusText = "Esta nota ya no está en el documento. Vuelve a abrirla desde el sobre.";
            return;
        }

        var texto = NoteTextBox.Text;
        var pagina = _notaPagina;
        var indice = _notaIndice;

        NoteTextRead.Text = string.IsNullOrWhiteSpace(texto) ? "(Esta nota está vacía)" : texto;
        ModoLectura(true);

        await ViewModel.UpdateNoteAsync(pagina, indice, texto);
    }

    private async void OnNoteDelete(object sender, RoutedEventArgs e)
    {
        if (_notaIndice < 0)
        {
            return;
        }

        var pagina = _notaPagina;
        var indice = _notaIndice;
        _notaIndice = -1;
        NotePopup.IsOpen = false;

        await ViewModel.RemoveNoteAsync(pagina, indice);
    }

    private void OnNoteClose(object sender, RoutedEventArgs e)
    {
        _notaIndice = -1;
        NotePopup.IsOpen = false;
    }

    /// <summary>Un clic fuera de la nota la comprime otra vez en el sobre.</summary>
    private void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!NotePopup.IsOpen)
        {
            return;
        }

        // Los clics dentro del propio panel (lápiz, disco, cerrar, el texto) no la cierran.
        if (NotePopup.Child is DependencyObject panel && EsDentro(e.OriginalSource as DependencyObject, panel))
        {
            return;
        }

        _notaIndice = -1;
        NotePopup.IsOpen = false;
    }

    /// <summary>Si el elemento está dentro del panel de la nota.</summary>
    private static bool EsDentro(DependencyObject? elemento, DependencyObject panel)
    {
        for (var actual = elemento; actual is not null; actual = System.Windows.Media.VisualTreeHelper.GetParent(actual))
        {
            if (ReferenceEquals(actual, panel))
            {
                return true;
            }
        }

        return false;
    }

    private void OnPageHandStatus(object? sender, string mensaje) => ViewModel.StatusText = mensaje;

    /// <summary>Menú «Insertar»: todo lo que se puede añadir al documento en un solo sitio.</summary>
    private void OnInsertMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = InsertButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };

        void Anyadir(string titulo, Ui.SymbolRegular icono, Action accion, string? atajo = null)
        {
            var elemento = new MenuItem
            {
                Header = titulo,
                Icon = Icono(icono),
                InputGestureText = atajo,
            };

            elemento.Click += (_, _) => accion();
            menu.Items.Add(elemento);
        }

        Anyadir("Texto para escribir…", Ui.SymbolRegular.TextFont24, () => ViewModel.IsTextMode = true);
        Anyadir("Imagen…", Ui.SymbolRegular.ImageAdd24, () => ViewModel.InsertImageCommand.Execute(null));
        Anyadir("Páginas de otro PDF…", Ui.SymbolRegular.DocumentAdd24, () => ViewModel.InsertPagesCommand.Execute(null));
        menu.Items.Add(new Separator());
        Anyadir("Enlace web…", Ui.SymbolRegular.Link24, () => ViewModel.StartLinkCommand.Execute(null));
        Anyadir("Campo de formulario…", Ui.SymbolRegular.FormNew24, () => ViewModel.IsFieldMode = true);
        Anyadir("Firma dibujada…", Ui.SymbolRegular.Pen24, () => ViewModel.SignWithDrawingCommand.Execute(null));
        menu.Items.Add(new Separator());
        Anyadir("Marca de agua…", Ui.SymbolRegular.TextEffects24, () => ViewModel.AddWatermarkCommand.Execute(null));
        Anyadir("Numerar páginas…", Ui.SymbolRegular.DocumentPageNumber24, () => ViewModel.AddPageNumbersCommand.Execute(null));

        menu.IsOpen = true;
    }

    /// <summary>
    /// Menú del botón derecho: lo que se puede hacer con lo que hay bajo el cursor.
    /// </summary>
    private void OnPageContextRequested(object? sender, PageContextEventArgs e)
    {
        var objeto = ViewModel.HitTestObject(e.PageIndex, e.X, e.Y);

        var menu = new ContextMenu
        {
            PlacementTarget = sender as UIElement,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
        };

        var copiar = new MenuItem
        {
            Header = "Copiar el texto seleccionado",
            Icon = Icono(Ui.SymbolRegular.Copy24),
            Command = ViewModel.CopySelectionCommand,
            IsEnabled = ViewModel.SelectedText.Length > 0,
        };

        menu.Items.Add(copiar);

        // Con una herramienta de dibujo activa lo primero que hace falta es su color y su grosor.
        var herramienta = ViewModel.CurrentAnnotationKind;

        if (herramienta is PiDF.Annotations.AnnotationKind.Ink
            or PiDF.Annotations.AnnotationKind.Highlight
            or PiDF.Annotations.AnnotationKind.Square
            or PiDF.Annotations.AnnotationKind.Underline
            or PiDF.Annotations.AnnotationKind.StrikeOut)
        {
            var color = new MenuItem
            {
                Header = "Color de la herramienta…",
                Icon = Icono(Ui.SymbolRegular.Color24),
            };

            color.Click += (_, _) => ViewModel.ElegirColorDeHerramienta();
            menu.Items.Add(color);

            if (herramienta != PiDF.Annotations.AnnotationKind.Highlight)
            {
                var grosor = new MenuItem
                {
                    Header = "Grosor del trazo",
                    Icon = Icono(Ui.SymbolRegular.LineHorizontal124),
                };

                foreach (var ancho in new[] { 0.5, 1, 2, 3, 5, 8 })
                {
                    var opcion = new MenuItem
                    {
                        Header = $"{ancho} pt",
                        IsCheckable = true,
                        IsChecked = Math.Abs(ViewModel.GrosorDeHerramienta - ancho) < 0.01,
                    };

                    opcion.Click += (_, _) => ViewModel.CambiarGrosorDeHerramienta(ancho);
                    grosor.Items.Add(opcion);
                }

                menu.Items.Add(grosor);
            }

            menu.Items.Add(new Separator());
        }

        var editarTexto = new MenuItem
        {
            Header = "Editar el texto de aquí…",
            Icon = Icono(Ui.SymbolRegular.Edit24),
        };
        editarTexto.Click += (_, _) => _ = ViewModel.ReplaceTextAtAsync(e.PageIndex, e.X, e.Y);
        menu.Items.Add(editarTexto);

        var anotacion = ViewModel.FindAnnotationAt(e.PageIndex, e.X, e.Y);

        if (anotacion is { } nota && !string.IsNullOrWhiteSpace(nota.Contents))
        {
            var leer = new MenuItem
            {
                Header = "Leer la nota",
                Icon = Icono(Ui.SymbolRegular.Comment24),
            };
            leer.Click += (_, _) => MessageBox.Show(
                this,
                nota.Contents,
                $"Nota de la página {e.PageIndex + 1}",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            menu.Items.Add(leer);
        }

        if (anotacion is not null)
        {
            var quitarNota = new MenuItem
            {
                Header = "Quitar esta nota",
                Icon = Icono(Ui.SymbolRegular.Delete24),
            };
            quitarNota.Click += (_, _) => _ = ViewModel.RemoveAnnotationAtAsync(e.PageIndex, e.X, e.Y);
            menu.Items.Add(quitarNota);
        }

        if (objeto.Kind != PdfStamping.HitKind.None)
        {
            var mover = new MenuItem
            {
                Header = "Mover este objeto",
                Icon = Icono(Ui.SymbolRegular.ArrowMove24),
            };

            foreach (var (titulo, icono, dx, dy) in new (string, Ui.SymbolRegular, double, double)[]
            {
                ("10 pt a la izquierda", Ui.SymbolRegular.ArrowLeft24, -10, 0),
                ("10 pt a la derecha", Ui.SymbolRegular.ArrowRight24, 10, 0),
                ("10 pt arriba", Ui.SymbolRegular.ArrowUp24, 0, -10),
                ("10 pt abajo", Ui.SymbolRegular.ArrowDown24, 0, 10),
            })
            {
                var elemento = new MenuItem
                {
                    Header = titulo,
                    Icon = Icono(icono),
                };

                elemento.Click += (_, _) => _ = ViewModel.MoveHitAsync(e.PageIndex, e.X, e.Y, dx, dy);
                mover.Items.Add(elemento);
            }

            menu.Items.Add(mover);

            var tamano = new MenuItem
            {
                Header = "Tamaño de este objeto…",
                Icon = Icono(Ui.SymbolRegular.Resize24),
            };
            tamano.Click += (_, _) => _ = ViewModel.ResizeObjectAsync(e.PageIndex, e.X, e.Y);
            menu.Items.Add(tamano);

            var recortarObjeto = new MenuItem
            {
                Header = "Recortar a la zona marcada",
                Icon = Icono(Ui.SymbolRegular.Crop24),
                IsEnabled = ViewModel.HasPendingArea || ViewModel.HasPendingCrop,
            };
            recortarObjeto.Click += (_, _) => _ = ViewModel.CropObjectToAreaAsync(e.PageIndex, e.X, e.Y);
            menu.Items.Add(recortarObjeto);

            var frente = new MenuItem
            {
                Header = "Traer al frente",
                Icon = Icono(Ui.SymbolRegular.LayerDiagonal24),
            };
            frente.Click += (_, _) => _ = ViewModel.ReorderObjectAsync(e.PageIndex, e.X, e.Y, alFrente: true);
            menu.Items.Add(frente);

            var fondo = new MenuItem
            {
                Header = "Enviar al fondo",
                Icon = Icono(Ui.SymbolRegular.Stack24),
            };
            fondo.Click += (_, _) => _ = ViewModel.ReorderObjectAsync(e.PageIndex, e.X, e.Y, alFrente: false);
            menu.Items.Add(fondo);

            var quitar = new MenuItem
            {
                Header = "Quitar este objeto",
                Icon = Icono(Ui.SymbolRegular.Delete24),
            };
            quitar.Click += (_, _) => _ = ViewModel.RemoveObjectAtAsync(e.PageIndex, e.X, e.Y);
            menu.Items.Add(quitar);
        }
        else
        {
            var quitarZona = new MenuItem { Header = "Quitar lo que hay en este punto", IsEnabled = false };
            menu.Items.Add(quitarZona);
        }

        menu.Items.Add(new Separator());

        var marcarZona = new MenuItem
        {
            Header = "Seleccionar una zona",
            Icon = Icono(Ui.SymbolRegular.SelectObject24),
            IsCheckable = true,
            IsChecked = ViewModel.IsAreaSelectMode,
        };
        marcarZona.Click += (_, _) => ViewModel.IsAreaSelectMode = !ViewModel.IsAreaSelectMode;
        menu.Items.Add(marcarZona);

        var copiarZona = new MenuItem
        {
            Header = "Copiar la zona marcada",
            Icon = Icono(Ui.SymbolRegular.Copy24),
            Command = ViewModel.CopyAreaCommand,
            IsEnabled = ViewModel.HasPendingArea || ViewModel.HasPendingCrop,
        };
        menu.Items.Add(copiarZona);

        var pegar = new MenuItem
        {
            Header = "Pegar aquí",
            Icon = Icono(Ui.SymbolRegular.ClipboardPaste24),
            Command = ViewModel.PasteClipboardCommand,
        };
        menu.Items.Add(pegar);

        var borrarZona = new MenuItem
        {
            Header = "Borrar lo que hay en la zona marcada",
            Icon = Icono(Ui.SymbolRegular.Eraser24),
            Command = ViewModel.DeleteAreaCommand,
            IsEnabled = ViewModel.HasPendingArea || ViewModel.HasPendingCrop,
        };
        menu.Items.Add(borrarZona);

        menu.Items.Add(new Separator());

        var mano = new MenuItem
        {
            Header = "Herramienta de mano",
            Icon = Icono(Ui.SymbolRegular.HandLeft24),
            IsCheckable = true,
            IsChecked = ViewModel.IsHandMode,
        };
        mano.Click += (_, _) => ViewModel.IsHandMode = !ViewModel.IsHandMode;
        menu.Items.Add(mano);

        var ajustar = new MenuItem
        {
            Header = "Ajustar al ancho",
            Icon = Icono(Ui.SymbolRegular.AutoFitWidth24),
            Command = ViewModel.FitWidthCommand,
        };
        menu.Items.Add(ajustar);

        var girar = new MenuItem
        {
            Header = "Girar la página a la derecha",
            Icon = Icono(Ui.SymbolRegular.ArrowRotateClockwise24),
            Command = ViewModel.RotateRightCommand,
        };
        menu.Items.Add(girar);

        menu.Items.Add(new Separator());

        var imprimir = new MenuItem
        {
            Header = "Imprimir…",
            Icon = Icono(Ui.SymbolRegular.Print24),
        };
        imprimir.Click += (_, _) => PrintCurrentDocument();
        menu.Items.Add(imprimir);

        menu.IsOpen = true;
    }

    private void OnPageTextSelectionChanged(object? sender, PageTextSelectionEventArgs e)
        => ViewModel.SetTextSelection(e.PageIndex, e.Start, e.Length);

    /// <summary>Ventana «Cuenta»: entrar, plan, puntos, equipos e impresoras compartidas.</summary>
    private void OpenAccount()
    {
        var cuenta = new PiDF.App.Cloud.AccountViewModel(_cloud);

        new AccountWindow(cuenta) { Owner = this }.ShowDialog();
    }

    /// <summary>
    /// Menú del avatar de la cabecera: entrar o crear la cuenta, los equipos con sesión
    /// abierta y la compra de licencia. Se arma al abrirlo para que siempre esté al día.
    /// </summary>
    private void OnAccountButtonClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu
        {
            PlacementTarget = AccountButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
        };

        void Anyadir(string titulo, Ui.SymbolRegular icono, Action accion, bool activo = true)
        {
            var elemento = new MenuItem { Header = titulo, Icon = Icono(icono), IsEnabled = activo };
            elemento.Click += (_, _) => accion();
            menu.Items.Add(elemento);
        }

        var cuenta = _cloud.Account;

        if (!_cloud.IsSignedIn)
        {
            var titulo = new MenuItem { Header = "Sin sesión", IsEnabled = false };
            menu.Items.Add(titulo);
            menu.Items.Add(new Separator());

            Anyadir("Iniciar sesión", Ui.SymbolRegular.Person24, OpenAccount);
            Anyadir("Crear una cuenta", Ui.SymbolRegular.PersonAdd24, OpenAccount);
        }
        else
        {
            var titulo = new MenuItem
            {
                Header = string.IsNullOrWhiteSpace(_cloud.Email) ? "Cuenta" : _cloud.Email,
                IsEnabled = false,
            };
            menu.Items.Add(titulo);
            menu.Items.Add(new Separator());

            Anyadir("Mi cuenta y licencia", Ui.SymbolRegular.Person24, OpenAccount);
            Anyadir("Comprar o renovar", Ui.SymbolRegular.WalletCreditCard24, OpenAccount);
            Anyadir("Dispositivos con la sesión abierta", Ui.SymbolRegular.DeviceEq24, MostrarDispositivos);
            Anyadir("Compartir impresoras", Ui.SymbolRegular.Print24, OpenCloud);

            menu.Items.Add(new Separator());
            Anyadir("Cerrar sesión", Ui.SymbolRegular.SignOut24, () =>
            {
                _cloud.SignOutCommand.Execute(null);
                ViewModel.StatusText = "Sesión cerrada en este equipo.";
            });
        }

        menu.IsOpen = true;
    }

    /// <summary>Lista los equipos con la cuenta abierta, con cuándo se vieron por última vez.</summary>
    private void MostrarDispositivos()
    {
        var lista = _cloud.Account.Devices;
        _ = ActualizarDispositivosAsync();
        return;

        async Task ActualizarDispositivosAsync()
        {
            await _cloud.Account.RefreshAsync();

            if (lista.Count == 0)
            {
                MessageBox.Show(
                    "No hay otros equipos con la cuenta abierta.",
                    "Dispositivos",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var texto = string.Join(
                Environment.NewLine,
                lista.Select(equipo => $"• {equipo.Title} — {equipo.Detail}"));

            MessageBox.Show(texto, "Dispositivos con tu cuenta", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>
    /// La ventana de la nube se abre sin bloquear, y el modelo se conserva para que el
    /// servidor de impresión siga funcionando aunque se cierre la ventana.
    /// </summary>
    private void OpenCloud()
    {
        if (_cloudWindow is not null)
        {
            _cloudWindow.Show();
            _cloudWindow.Activate();
            ViewModel.StatusText = "Ventana de la nube abierta.";
            return;
        }

        _cloudWindow = new CloudWindow(_cloud) { Owner = this };
        _cloudWindow.Closed += (_, _) => _cloudWindow = null;
        _cloudWindow.Show();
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

            // Anterior/Siguiente y el número de página mueven la vista de verdad. Cuando el
            // cambio viene de desplazarse con el ratón no se toca el desplazamiento.
            if (!_updatingFromScroll && ViewModel.CurrentPage > 0)
            {
                ScrollToPage(ViewModel.CurrentPage - 1);
            }
        }

        if (e.PropertyName == nameof(MainViewModel.HasPendingArea) && !ViewModel.HasPendingArea)
        {
            LimpiarSeleccionEnElVisor();
        }
    }

    /// <summary>Quita el marco azul de la selección de todas las páginas visibles.</summary>
    private void LimpiarSeleccionEnElVisor()
    {
        foreach (var presenter in EncontrarDescendientes<PdfPagePresenter>(Viewport))
        {
            presenter.ClearSelection();
        }
    }

    private static IEnumerable<T> EncontrarDescendientes<T>(DependencyObject padre)
        where T : DependencyObject
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(padre); index++)
        {
            var hijo = System.Windows.Media.VisualTreeHelper.GetChild(padre, index);

            if (hijo is T encontrado)
            {
                yield return encontrado;
            }

            foreach (var nieto in EncontrarDescendientes<T>(hijo))
            {
                yield return nieto;
            }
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

            case Key.PageDown when control:
                GoToPage(ViewModel.CurrentPage + 1);
                e.Handled = true;
                return;

            case Key.PageUp when control:
                GoToPage(ViewModel.CurrentPage - 1);
                e.Handled = true;
                return;

            case Key.Home when control && !inTextBox:
                GoToPage(1);
                e.Handled = true;
                return;

            case Key.End when control && !inTextBox:
                GoToPage(ViewModel.Session?.PageCount ?? 1);
                e.Handled = true;
                return;
        }
    }

    /// <summary>Salta a una página concreta, sin salirse del documento.</summary>
    private void GoToPage(int page)
    {
        var total = ViewModel.Session?.PageCount ?? 0;
        if (total <= 0)
        {
            return;
        }

        ViewModel.CurrentPage = Math.Clamp(page, 1, total);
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
            // El diálogo de impresión es de WPF y tiene que abrirse en el hilo de la ventana;
            // dentro de Task.Run fallaba con «el subproceso debe ser STA».
            var dialog = new System.Windows.Controls.PrintDialog();

            // Si el usuario fijó una impresora para documentos, se propone esa.
            if (!string.IsNullOrWhiteSpace(ViewModel.DocumentPrinter))
            {
                try
                {
                    using var server = new System.Printing.LocalPrintServer();
                    dialog.PrintQueue = server.GetPrintQueue(ViewModel.DocumentPrinter);
                }
                catch (Exception exception) when (exception is System.Printing.PrintQueueException or InvalidOperationException)
                {
                    // La impresora ya no existe: se sigue con la predeterminada.
                }
            }

            if (dialog.ShowDialog() != true)
            {
                ViewModel.StatusText = "Impresión cancelada.";
                return;
            }

            var cola = dialog.PrintQueue;
            var ticket = dialog.PrintTicket;

            ViewModel.StatusText = $"Enviando a «{cola?.FullName}»…";

            var result = await Task.Run(() => PdfPrinter.Print(
                content,
                new PrintOptions
                {
                    PrinterName = cola?.FullName,
                    Ticket = ticket,
                    DocumentName = ViewModel.DocumentName,
                })).ConfigureAwait(true);

            ViewModel.StatusText = result.Message;
        }
        catch (Exception exception)
        {
            // Cualquier fallo de impresión se cuenta en la barra de estado; nunca se deja
            // escapar, porque el manejador es «async void» y cerraría la aplicación.
            ViewModel.StatusText = $"No se pudo imprimir: {exception.Message}";
        }
    }
}
