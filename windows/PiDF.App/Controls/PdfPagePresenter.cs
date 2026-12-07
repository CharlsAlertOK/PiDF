using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using PiDF.App.Rendering;
using PiDF.Pdfium;

namespace PiDF.App.Controls;

/// <summary>
/// Dibuja una pÃ¡gina del documento por teselas. Solo pide las teselas visibles,
/// de modo que el zoom alto no multiplica la memoria.
/// </summary>
public sealed class PdfPagePresenter : FrameworkElement
{
    private const int TileSize = 512;
    private const int PrefetchTiles = 1;

    public static readonly DependencyProperty SessionProperty = DependencyProperty.Register(
        nameof(Session),
        typeof(PdfDocumentSession),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(
            null,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            OnSessionChanged));

    public static readonly DependencyProperty PageIndexProperty = DependencyProperty.Register(
        nameof(PageIndex),
        typeof(int),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, OnPageIndexChanged));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom),
        typeof(double),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(
            1d,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Activa el modo de selecciÃ³n de zona con el ratÃ³n.</summary>
    public static readonly DependencyProperty IsSelectionEnabledProperty = DependencyProperty.Register(
        nameof(IsSelectionEnabled),
        typeof(bool),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(false, OnSelectionEnabledChanged));

    /// <summary>Activa el modo de arrastrar una imagen que ya estÃ¡ en la pÃ¡gina.</summary>
    public static readonly DependencyProperty IsImageMoveEnabledProperty = DependencyProperty.Register(
        nameof(IsImageMoveEnabled),
        typeof(bool),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(false, OnImageMoveEnabledChanged));

    /// <summary>Activa la herramienta de mano: seleccionar y arrastrar cualquier objeto.</summary>
    public static readonly DependencyProperty IsHandToolProperty = DependencyProperty.Register(
        nameof(IsHandTool),
        typeof(bool),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(false, OnHandToolChanged));

    /// <summary>
    /// Herramienta de anotaciÃ³n activa (vacÃ­o: ninguna). Con una activa, arrastrar sobre
    /// la pÃ¡gina crea la anotaciÃ³n en vez de seleccionar texto.
    /// </summary>
    public static readonly DependencyProperty AnnotationToolProperty = DependencyProperty.Register(
        nameof(AnnotationTool),
        typeof(string),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(string.Empty, OnAnnotationToolChanged));

    public static readonly DependencyProperty TextSelectionProperty = DependencyProperty.Register(
        nameof(TextSelection),
        typeof(PdfTextSelection),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>PÃ¡gina donde estÃ¡ la zona marcada (recorte o selecciÃ³n). -1 si no hay.</summary>
    public static readonly DependencyProperty MarkedAreaPageProperty = DependencyProperty.Register(
        nameof(MarkedAreaPage),
        typeof(int),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Zona marcada en puntos PDF, con el cero arriba a la izquierda.</summary>
    public static readonly DependencyProperty MarkedAreaProperty = DependencyProperty.Register(
        nameof(MarkedArea),
        typeof(Rect),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(Rect.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SearchHighlightsProperty = DependencyProperty.Register(
        nameof(SearchHighlights),
        typeof(IReadOnlyList<PdfSearchHighlight>),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(null, OnSearchHighlightsChanged));

    private static readonly Pen BorderPen = CreateBorderPen();
    private static readonly Brush SelectionFill = CreateSelectionFill();
    private static readonly Pen SelectionPen = CreateSelectionPen();
    private static readonly Pen ObjectPen = CreateObjectPen();
    private static readonly Brush HighlightFill = CreateBrush(0x70, 0xFF, 0xD5, 0x2F);
    private static readonly Brush CurrentHighlightFill = CreateBrush(0xC0, 0xFF, 0x9F, 0x1F);
    private static readonly Pen InkPen = CreateInkPen();
    private static readonly Brush HandleFill = CreateBrush(0xFF, 0xFF, 0xFF, 0xFF);

    private readonly HashSet<PdfTileKey> _pending = [];
    private ScrollViewer? _scrollViewer;
    private int _tileScaleMilli;
    private Point? _dragOrigin;
    private Rect _selection;
    private bool _dragging;

    // Arrastrar dentro de la zona marcada mueve todo su contenido.
    private bool _areaDragging;
    private Point _areaOrigin;
    private Vector _areaOffset;
    private static readonly Pen MarkedAreaPen = CreateMarkedAreaPen();

    private bool _imageDragging;
    private bool _annotating;
    private int? _handObject;
    private Point? _handOrigin;
    private (double X, double Y) _handStart;
    private Rect _objectRect;
    private Vector _objectOffset;
    private bool _handDragging;

    /// <summary>Radio en DIP de los cuadraditos que estiran el objeto.</summary>
    private const double EsquinaRadio = 5;

    /// <summary>RectÃ¡ngulo (en DIP) del Ãºltimo objeto tocado, para enseÃ±ar las esquinas.</summary>
    private Rect _objetoFijado;
    private Point _objetoFijadoPunto;
    private int _esquinaActiva = -1;
    private Rect _rectAlEmpezarTamano;
    private Point _puntoAlEmpezarTamano;

    /// <summary>Sobres de las notas de esta pÃ¡gina: Ã­ndice de la anotaciÃ³n y su hueco.</summary>
    private readonly List<(int Indice, Rect Area, string Texto)> _sobresVisibles = [];
    private Point? _raton;
    private PdfTextLayout? _layout;
    private Task<PdfTextLayout>? _layoutTask;
    private int _layoutPageIndex = -1;
    private int _textAnchor = -1;
    private int _textoInicio;
    private int _textoLongitud;
    private bool _selecting;
    private PdfSearchHighlight? _pendingFocus;
    private List<Point>? _stroke;

    public PdfPagePresenter()
    {
        ClipToBounds = true;
        Focusable = true;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        MouseRightButtonUp += OnMouseRightButtonUp;

        // En tÃºnel: la mano tiene que enterarse antes que cualquier hijo del visor.
        PreviewMouseLeftButtonDown += OnPreviewMouseDown;
    }

    private void OnPreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ManoActiva && Session is not null)
        {
            Cursor = System.Windows.Input.Cursors.SizeAll;
            return;
        }

        ActualizarCursor();
    }

    /// <summary>BotÃ³n derecho: se avisa a la ventana para que abra el menÃº de esa zona.</summary>
    private void OnMouseRightButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Session is null)
        {
            return;
        }

        var punto = e.GetPosition(this);
        var zoom = Zoom <= 0 ? 1 : Zoom;

        ContextRequested?.Invoke(
            this,
            new PageContextEventArgs(PageIndex, punto.X / zoom, punto.Y / zoom, punto));

        e.Handled = true;
    }

    /// <summary>
    /// Sin esto el lector de pantalla no ve la pÃ¡gina: un <see cref="FrameworkElement"/> normal
    /// no crea ningÃºn objeto de automatizaciÃ³n.
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PdfPageAutomationPeer(this);

    /// <summary>Se dispara al soltar el ratÃ³n con una zona vÃ¡lida, en puntos PDF.</summary>
    public event EventHandler<PageSelectionEventArgs>? SelectionCompleted;

    /// <summary>Se dispara cuando el usuario hace clic sin arrastrar.</summary>
    public event EventHandler? SelectionCleared;

    /// <summary>Se dispara cuando cambia la selecciÃ³n de texto con el ratÃ³n.</summary>
    public event EventHandler<PageTextSelectionEventArgs>? TextSelectionChanged;

    public bool IsSelectionEnabled
    {
        get => (bool)GetValue(IsSelectionEnabledProperty);
        set => SetValue(IsSelectionEnabledProperty, value);
    }

    /// <summary>PÃ¡gina donde estÃ¡ la zona marcada. -1 si no hay ninguna.</summary>
    public int MarkedAreaPage
    {
        get => (int)GetValue(MarkedAreaPageProperty);
        set => SetValue(MarkedAreaPageProperty, value);
    }

    /// <summary>Zona marcada en puntos PDF, con el cero arriba a la izquierda.</summary>
    public Rect MarkedArea
    {
        get => (Rect)GetValue(MarkedAreaProperty);
        set => SetValue(MarkedAreaProperty, value);
    }

    public string AnnotationTool
    {
        get => (string)GetValue(AnnotationToolProperty);
        set => SetValue(AnnotationToolProperty, value);
    }

    /// <summary>El usuario ha arrastrado con una herramienta de anotaciÃ³n activa.</summary>
    public event EventHandler<PageSelectionEventArgs>? AnnotationRequested;

    /// <summary>Trazo libre terminado (herramienta de lÃ¡piz).</summary>
    public event EventHandler<PageInkEventArgs>? InkRequested;

    /// <summary>El usuario ha arrastrado una imagen: origen y desplazamiento, en puntos PDF.</summary>
    public event EventHandler<PageImageMoveEventArgs>? ImageMoveRequested;

    /// <summary>El usuario ha arrastrado un objeto con la mano, en puntos PDF.</summary>
    public event EventHandler<PageObjectEventArgs>? ObjectMoveRequested;

    /// <summary>El usuario ha estirado una esquina del objeto seleccionado.</summary>
    public event EventHandler<PageObjectResizeEventArgs>? ObjectResizeRequested;

    /// <summary>El usuario ha seleccionado texto con una herramienta de marca.</summary>
    public event EventHandler<PageTextMarkEventArgs>? TextMarkRequested;

    /// <summary>El usuario ha hecho un clic suelto sobre la pÃ¡gina (sin arrastrar).</summary>
    public event EventHandler<PageContextEventArgs>? PageClicked;

    /// <summary>El usuario ha pulsado encima de una nota y quiere leerla.</summary>
    public event EventHandler<PageNoteEventArgs>? NoteOpenRequested;

    /// <summary>El usuario quiere poner una nota nueva en ese punto.</summary>
    public event EventHandler<PageContextEventArgs>? NotePlaceRequested;

    /// <summary>Notas del documento, para dibujarlas como sobres.</summary>
    public IReadOnlyList<PdfNoteMarker>? Notes
    {
        get => (IReadOnlyList<PdfNoteMarker>?)GetValue(NotesProperty);
        set => SetValue(NotesProperty, value);
    }

    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(
        nameof(Notes),
        typeof(IReadOnlyList<PdfNoteMarker>),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>El usuario ha pulsado con el botÃ³n derecho sobre la pÃ¡gina.</summary>
    public event EventHandler<PageContextEventArgs>? ContextRequested;

    /// <summary>El usuario arrastrÃ³ dentro de la zona marcada para recolocar su contenido.</summary>
    public event EventHandler<PageAreaMoveEventArgs>? MarkedAreaMoveRequested;

    /// <summary>Mensaje para la barra de estado mientras se usa la mano.</summary>
    public event EventHandler<string>? HandStatusChanged;

    public bool IsHandTool
    {
        get => (bool)GetValue(IsHandToolProperty);
        set => SetValue(IsHandToolProperty, value);
    }

    public bool IsImageMoveEnabled
    {
        get => (bool)GetValue(IsImageMoveEnabledProperty);
        set => SetValue(IsImageMoveEnabledProperty, value);
    }

    /// <summary>Texto seleccionado que debe resaltarse (de cualquier pÃ¡gina).</summary>
    public PdfTextSelection? TextSelection
    {
        get => (PdfTextSelection?)GetValue(TextSelectionProperty);
        set => SetValue(TextSelectionProperty, value);
    }

    /// <summary>Coincidencias de bÃºsqueda que deben resaltarse.</summary>
    public IReadOnlyList<PdfSearchHighlight>? SearchHighlights
    {
        get => (IReadOnlyList<PdfSearchHighlight>?)GetValue(SearchHighlightsProperty);
        set => SetValue(SearchHighlightsProperty, value);
    }

    /// <summary>Zona seleccionada en DIP (para dibujar).</summary>
    public Rect SelectionDip => _selection;

    public PdfDocumentSession? Session
    {
        get => (PdfDocumentSession?)GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    public int PageIndex
    {
        get => (int)GetValue(PageIndexProperty);
        set => SetValue(PageIndexProperty, value);
    }

    /// <summary>DIP por punto PDF: 1.0 equivale al 100 %.</summary>
    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    private PdfPageGeometry PageGeometry
    {
        get
        {
            var session = Session;
            return session is null || PageIndex < 0 || PageIndex >= session.PageCount
                ? default
                : session.Pages[PageIndex];
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var page = PageGeometry;
        return page.Width <= 0 || page.Height <= 0
            ? new Size(0, 0)
            : new Size(page.Width * Zoom, page.Height * Zoom);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var session = Session;
        var page = PageGeometry;

        if (session is null || page.Width <= 0 || page.Height <= 0)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        var deviceScale = Zoom * dpi.DpiScaleX;
        var pageWidth = page.Width * Zoom;
        var pageHeight = page.Height * Zoom;

        drawingContext.DrawRectangle(Brushes.White, BorderPen, new Rect(0, 0, pageWidth, pageHeight));

        var deviceWidth = Math.Max(1, (int)Math.Ceiling(page.Width * deviceScale));
        var deviceHeight = Math.Max(1, (int)Math.Ceiling(page.Height * deviceScale));
        var scaleMilli = (int)Math.Round(deviceScale * 1000);

        // Un cambio de escala muy pequeño (al aparecer la barra de desplazamiento, por ejemplo)
        // no justifica volver a pintar: se reutilizan las teselas y se estiran un poco.
        if (_tileScaleMilli == 0 || Math.Abs(scaleMilli - _tileScaleMilli) > Math.Max(1, _tileScaleMilli / 50))
        {
            _tileScaleMilli = scaleMilli;
            _pending.Clear();
        }

        var escalaTesela = _tileScaleMilli;

        var visible = GetVisibleRect(pageWidth, pageHeight);
        if (visible.IsEmpty)
        {
            DrawOverlays(drawingContext);
            return;
        }

        var tileDip = TileSize / dpi.DpiScaleX;
        var firstColumn = Math.Max(0, (int)Math.Floor(visible.X / tileDip) - PrefetchTiles);
        var firstRow = Math.Max(0, (int)Math.Floor(visible.Y / tileDip) - PrefetchTiles);
        var lastColumn = (int)Math.Ceiling(visible.Right / tileDip) + PrefetchTiles;
        var lastRow = (int)Math.Ceiling(visible.Bottom / tileDip) + PrefetchTiles;

        for (var row = firstRow; row <= lastRow; row++)
        {
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var tileX = column * TileSize;
                var tileY = row * TileSize;

                if (tileX >= deviceWidth || tileY >= deviceHeight)
                {
                    continue;
                }

                var tileWidth = Math.Min(TileSize, deviceWidth - tileX);
                var tileHeight = Math.Min(TileSize, deviceHeight - tileY);
                var key = new PdfTileKey(session.Id, PageIndex, escalaTesela, column, row);

                if (PdfDocumentSession.TryGetTile(key, out var image))
                {
                    var destination = new Rect(
                        tileX / dpi.DpiScaleX,
                        tileY / dpi.DpiScaleX,
                        tileWidth / dpi.DpiScaleX,
                        tileHeight / dpi.DpiScaleX);

                    drawingContext.DrawImage(image, destination);
                }
                else if (_pending.Add(key))
                {
                    session.RequestTile(new RenderRequest
                    {
                        Key = key,
                        PageDeviceWidth = deviceWidth,
                        PageDeviceHeight = deviceHeight,
                        TileX = tileX,
                        TileY = tileY,
                        TileWidth = tileWidth,
                        TileHeight = tileHeight,
                        DpiScale = dpi.DpiScaleX,
                        Visible = true,
                    });
                }
            }
        }

        DrawOverlays(drawingContext);
    }

    private void DrawOverlays(DrawingContext drawingContext)    {
        var zoom = Zoom <= 0 ? 1 : Zoom;
        var layout = _layout;

        if (layout is not null)
        {
            var highlights = SearchHighlights;
            if (highlights is not null)
            {
                foreach (var highlight in highlights)
                {
                    if (highlight.PageIndex != PageIndex || highlight.Length <= 0)
                    {
                        continue;
                    }

                    var brush = highlight.IsCurrent ? CurrentHighlightFill : HighlightFill;
                    foreach (var box in layout.Rectangles(highlight.Start, highlight.Length))
                    {
                        drawingContext.DrawRectangle(brush, null, ToDip(box, zoom));
                    }
                }
            }

            var selection = TextSelection;
            if (selection is { IsEmpty: false } && selection.PageIndex == PageIndex)
            {
                foreach (var box in layout.Rectangles(selection.Start, selection.Length))
                {
                    drawingContext.DrawRectangle(SelectionFill, null, ToDip(box, zoom));
                }
            }
        }

        if (!_selection.IsEmpty && Session is not null)
        {
            drawingContext.DrawRectangle(SelectionFill, SelectionPen, _selection);
        }

        // Zona marcada: se ve dÃ³nde estÃ¡ y, si se arrastra, hacia dÃ³nde va.
        if (MarkedAreaPage == PageIndex && !MarkedArea.IsEmpty)
        {
            var zoomZona = Zoom <= 0 ? 1 : Zoom;
            var zona = new Rect(
                (MarkedArea.X * zoomZona) + _areaOffset.X,
                (MarkedArea.Y * zoomZona) + _areaOffset.Y,
                MarkedArea.Width * zoomZona,
                MarkedArea.Height * zoomZona);

            var relleno = _areaDragging ? SelectionFill : null;
            drawingContext.DrawRectangle(relleno, MarkedAreaPen, zona);
        }

        if (!_objectRect.IsEmpty)
        {
            var contorno = new Rect(
                _objectRect.X + _objectOffset.X,
                _objectRect.Y + _objectOffset.Y,
                _objectRect.Width,
                _objectRect.Height);

            // Un velo suave dentro del contorno deja claro quÃ© se estÃ¡ moviendo.
            drawingContext.DrawRectangle(SelectionFill, ObjectPen, contorno);
        }

        // Esquinas para estirar lo Ãºltimo que se tocÃ³ con la mano.
        var paraEsquinas = Rect.Empty;

        if (_esquinaActiva >= 0)
        {
            paraEsquinas = _objectRect;
        }
        else if (!_objetoFijado.IsEmpty)
        {
            paraEsquinas = new Rect(
                _objetoFijado.X + _objectOffset.X,
                _objetoFijado.Y + _objectOffset.Y,
                _objetoFijado.Width,
                _objetoFijado.Height);
        }

        if (ManoActiva && paraEsquinas.Width >= 8 && paraEsquinas.Height >= 8)
        {
            foreach (var esquina in EsquinasDe(paraEsquinas))
            {
                drawingContext.DrawRectangle(
                    HandleFill,
                    ObjectPen,
                    new Rect(esquina.X - EsquinaRadio, esquina.Y - EsquinaRadio, EsquinaRadio * 2, EsquinaRadio * 2));
            }
        }

        if (_stroke is { Count: > 1 })
        {
            var figura = new StreamGeometry();
            using (var contexto = figura.Open())
            {
                contexto.BeginFigure(_stroke[0], isFilled: false, isClosed: false);
                contexto.PolyLineTo(_stroke.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
            }

            figura.Freeze();
            drawingContext.DrawGeometry(null, InkPen, figura);
        }

        DibujarSobres(drawingContext, zoom);
    }

    /// <summary>
    /// Localiza las notas de la página. El sobre lo pinta el propio PDF (la anotación trae su
    /// apariencia); aquí solo se guarda dónde están para poder abrirlas con el ratón. Con la
    /// herramienta de notas activa se enseña un sobre fantasma donde está el puntero.
    /// </summary>
    private void DibujarSobres(DrawingContext drawingContext, double zoom)
    {
        _sobresVisibles.Clear();

        var notas = Notes;

        if (notas is not null)
        {
            foreach (var nota in notas)
            {
                if (nota.PageIndex != PageIndex)
                {
                    continue;
                }

                var area = new Rect(
                    nota.Left * zoom,
                    nota.Top * zoom,
                    Math.Max(18, (nota.Right - nota.Left) * zoom),
                    Math.Max(18, (nota.Bottom - nota.Top) * zoom));

                // El sobre ya lo pinta el propio PDF (es una anotación con su apariencia):
                // dibujar otro encima dejaba dos sobres en el mismo sitio.
                _sobresVisibles.Add((nota.AnnotationIndex, area, nota.Text));
            }
        }

        Traza($"sobres pagina={PageIndex} notas={notas?.Count ?? 0} dibujados={_sobresVisibles.Count} herramienta='{AnnotationTool}'"
            + string.Concat(_sobresVisibles.Select(s => $" [{s.Area.X:0},{s.Area.Y:0},{s.Area.Width:0}x{s.Area.Height:0}]")));

        if (AnnotationTool == "Note" && _raton is { } raton)
        {
            var fantasma = new Rect(raton.X, raton.Y, 26 * zoom, 26 * zoom);
            DibujarSobre(drawingContext, fantasma, 0.55);
        }
    }

    private static void DibujarSobre(DrawingContext drawingContext, Rect area, double opacidad)
    {
        drawingContext.PushOpacity(opacidad);

        var cuerpo = new SolidColorBrush(Color.FromRgb(0xFF, 0xF3, 0xC4));
        cuerpo.Freeze();

        var borde = new SolidColorBrush(Color.FromRgb(0xC9, 0xA2, 0x27));
        borde.Freeze();

        var lapiz = new Pen(borde, Math.Max(1, area.Width / 22));

        drawingContext.DrawRoundedRectangle(cuerpo, lapiz, area, 3, 3);

        var solapa = new StreamGeometry();
        using (var figura = solapa.Open())
        {
            figura.BeginFigure(new Point(area.Left + (area.Width * 0.12), area.Top + (area.Height * 0.12)), isFilled: false, isClosed: false);
            figura.LineTo(
                new Point(area.Left + (area.Width / 2), area.Top + (area.Height * 0.62)),
                isStroked: true,
                isSmoothJoin: false);
            figura.LineTo(
                new Point(area.Right - (area.Width * 0.12), area.Top + (area.Height * 0.12)),
                isStroked: true,
                isSmoothJoin: false);
        }

        solapa.Freeze();
        drawingContext.DrawGeometry(null, lapiz, solapa);
        drawingContext.Pop();
    }

    /// <summary>Si el clic cae en un sobre, avisa para abrir la nota. Devuelve si lo hizo.</summary>
    private bool AbrirNotaSiSePulso(System.Windows.Input.MouseButtonEventArgs e)
    {
        var punto = e.GetPosition(this);
        Traza($"clic nota en ({punto.X:0},{punto.Y:0}) sobres={_sobresVisibles.Count}");

        foreach (var sobre in _sobresVisibles)
        {
            if (!sobre.Area.Contains(punto))
            {
                continue;
            }

            NoteOpenRequested?.Invoke(
                this,
                new PageNoteEventArgs(PageIndex, sobre.Indice, sobre.Texto, sobre.Area.X, sobre.Area.Y));

            e.Handled = true;
            return true;
        }

        return false;
    }

    /// <summary>Con la herramienta de notas: sobre pulsado o nota nueva en ese punto.</summary>
    private void PulsarNota(System.Windows.Input.MouseButtonEventArgs e)
    {
        if (AbrirNotaSiSePulso(e))
        {
            return;
        }

        var punto = e.GetPosition(this);
        var zoom = Zoom <= 0 ? 1 : Zoom;

        NotePlaceRequested?.Invoke(
            this,
            new PageContextEventArgs(PageIndex, punto.X / zoom, punto.Y / zoom, punto));

        e.Handled = true;
    }

    private static Rect ToDip(PdfTextBox box, double zoom)
        => new(box.Left * zoom, box.Top * zoom, box.Width * zoom, box.Height * zoom);

    /// <summary>
    /// Pide el texto de la pÃ¡gina la primera vez que hace falta. Se extrae en segundo
    /// plano porque recorrer una pÃ¡gina densa tarda.
    /// </summary>
    private void EnsureTextLayout()
    {
        var session = Session;
        var pageIndex = PageIndex;

        if (session is null || _layoutTask is not null || pageIndex < 0 || pageIndex >= session.PageCount)
        {
            return;
        }

        _layoutPageIndex = pageIndex;
        _layoutTask = session.GetTextLayoutAsync(pageIndex);

        _layoutTask.ContinueWith(
            task =>
            {
                var layout = task.Status == TaskStatus.RanToCompletion ? task.Result : PdfTextLayout.Empty;

                _ = Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() =>
                    {
                        if (_layoutPageIndex != pageIndex)
                        {
                            return;
                        }

                        _layout = layout;
                        InvalidateVisual();

                        if (_pendingFocus is { } focus)
                        {
                            _pendingFocus = null;
                            FocusHighlight(focus);
                        }
                    }));
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void FocusHighlight(PdfSearchHighlight highlight)
    {
        var layout = _layout;
        if (layout is null || Zoom <= 0)
        {
            return;
        }

        var bounds = layout.BoundsOf(highlight.Start, highlight.Length);
        if (bounds.IsEmpty)
        {
            return;
        }

        var rect = ToDip(bounds, Zoom);
        rect.Inflate(8, 40);
        BringIntoView(rect);
    }

    private static void OnSearchHighlightsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;
        presenter.InvalidateVisual();

        if (e.NewValue is not IReadOnlyList<PdfSearchHighlight> highlights)
        {
            return;
        }

        foreach (var highlight in highlights)
        {
            if (highlight.IsCurrent && highlight.PageIndex == presenter.PageIndex)
            {
                if (presenter._layout is null)
                {
                    presenter.EnsureTextLayout();
                    presenter._pendingFocus = highlight;
                }
                else
                {
                    presenter.FocusHighlight(highlight);
                }

                break;
            }
        }
    }

    /// <summary>
    /// Deja una lÃ­nea en <c>%LOCALAPPDATA%\PiDF\mano.log</c>. Sirve para saber quÃ© pasa de
    /// verdad cuando el arrastre no responde, sin depender de lo que se ve en pantalla.
    /// </summary>
    private void Traza(string mensaje)
        => PiDF.App.Services.AppLog.Write("mano.log", $"pagina={PageIndex} {mensaje}");

    private void OnMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        Traza($"down {EstadoMano} sesion={(Session is not null)} herramienta='{AnnotationTool}' imagen={IsImageMoveEnabled}");

        if (Session is null)
        {
            return;
        }

        // Con una zona marcada, arrastrar dentro mueve todo lo que hay en ella.
        if (EmpezarArrastreDeZona(e))
        {
            return;
        }

        if (ManoActiva)
        {
            // Primero, si se pulsa en una de las esquinas del objeto seleccionado, se estira.
            if (EmpezarCambioDeTamano(e))
            {
                return;
            }

            EmpezarArrastreObjeto(e);
            return;
        }

        // Con la herramienta de notas: sobre encima de una nota se abre; en otro sitio se pone.
        if (AnnotationTool == "Note")
        {
            PulsarNota(e);
            return;
        }

        // En modo normal (ver), un clic encima de un sobre abre la nota igualmente.
        if (string.IsNullOrEmpty(AnnotationTool) && !IsSelectionEnabled && !IsImageMoveEnabled
            && AbrirNotaSiSePulso(e))
        {
            return;
        }

        // Resaltar, subrayar y tachar trabajan sobre el texto: se selecciona texto y se marca.
        if (EsHerramientaDeTexto)
        {
            SelectText(e);
            return;
        }

        // Doble clic sobre una nota o un comentario: se abre su menÃº para poder leerlo.
        if (e.ClickCount >= 2
            && string.IsNullOrEmpty(AnnotationTool)
            && Session is { } sesionDoble)
        {
            var puntoDoble = e.GetPosition(this);
            var zoomDoble = Zoom <= 0 ? 1 : Zoom;

            if (sesionDoble.FindAnnotationAt(PageIndex, puntoDoble.X / zoomDoble, puntoDoble.Y / zoomDoble) is not null)
            {
                ContextRequested?.Invoke(
                    this,
                    new PageContextEventArgs(PageIndex, puntoDoble.X / zoomDoble, puntoDoble.Y / zoomDoble, puntoDoble));

                e.Handled = true;
                return;
            }
        }

        if (IsImageMoveEnabled)
        {
            var punto = e.GetPosition(this);
            var zoomImagen = Zoom <= 0 ? 1 : Zoom;
            var encontrada = Session.FindHit(PageIndex, punto.X / zoomImagen, punto.Y / zoomImagen);

            if (encontrada.Kind != PdfStamping.HitKind.None)
            {
                var alto = Session.Pages[PageIndex].Height;

                _objectRect = new Rect(
                    encontrada.Left * zoomImagen,
                    (alto - encontrada.Top) * zoomImagen,
                    Math.Max(1, (encontrada.Right - encontrada.Left) * zoomImagen),
                    Math.Max(1, (encontrada.Top - encontrada.Bottom) * zoomImagen));
            }

            _handOrigin = punto;
            _objectOffset = default;
            _dragOrigin = punto;
            _imageDragging = true;
            _dragging = true;
            _annotating = false;
            _stroke = null;
            _selection = Rect.Empty;
            CaptureMouse();
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        if (!IsSelectionEnabled && string.IsNullOrEmpty(AnnotationTool))
        {
            SelectText(e);
            return;
        }

        _annotating = !string.IsNullOrEmpty(AnnotationTool);        _dragOrigin = e.GetPosition(this);
        _selection = new Rect(_dragOrigin.Value, _dragOrigin.Value);
        _dragging = true;

        if (IsInkTool)
        {
            _stroke = [_dragOrigin.Value];
        }

        CaptureMouse();
        e.Handled = true;
    }

    /// <summary>
    /// Si hay una zona marcada en esta pÃ¡gina y se pulsa dentro, empieza a moverse el
    /// bloque completo. Devuelve <c>true</c> cuando el clic ya estÃ¡ atendido.
    /// </summary>
    private bool EmpezarArrastreDeZona(System.Windows.Input.MouseButtonEventArgs e)
    {
        // Solo con la mano: asÃ­ Â«SeleccionarÂ» marca y Â«MoverÂ» recoloca, sin pisarse.
        if (!ManoActiva || MarkedAreaPage != PageIndex || MarkedArea.IsEmpty)
        {
            return false;
        }

        var zoom = Zoom <= 0 ? 1 : Zoom;
        var punto = e.GetPosition(this);
        var enPdf = new Point(punto.X / zoom, punto.Y / zoom);

        var zona = MarkedArea;
        if (!zona.Contains(enPdf))
        {
            return false;
        }

        _areaDragging = true;
        _areaOrigin = punto;
        _areaOffset = default;

        CaptureMouse();
        Cursor = System.Windows.Input.Cursors.SizeAll;
        InvalidateVisual();
        e.Handled = true;

        return true;
    }

    private bool IsInkTool => AnnotationTool is "Ink" or "Arrow";

    /// <summary>
    /// Herramientas que se aplican sobre el texto que se selecciona, como en Word: se arrastra
    /// por encima de las palabras y se marca exactamente eso, no un recuadro.
    /// </summary>
    private bool EsHerramientaDeTexto
        => AnnotationTool is "Highlight" or "Underline" or "StrikeOut";

    /// <summary>
    /// Si la herramienta de mano estÃ¡ activa. Se mira la propiedad enlazada y, como
    /// reserva, el modelo de la ventana: si el enlace no llegara, la mano funcionarÃ­a igual.
    /// </summary>
    private bool ManoActiva
    {
        get
        {
            if (IsHandTool)
            {
                return true;
            }

            return (Window.GetWindow(this)?.DataContext as PiDF.App.ViewModels.MainViewModel)?.IsHandMode == true;
        }
    }

    /// <summary>Las cuatro esquinas de un rectÃ¡ngulo, en orden: arriba-izquierda y siguientes.</summary>
    private static IEnumerable<Point> EsquinasDe(Rect rect)    {
        yield return new Point(rect.Left, rect.Top);
        yield return new Point(rect.Right, rect.Top);
        yield return new Point(rect.Left, rect.Bottom);
        yield return new Point(rect.Right, rect.Bottom);
    }

    /// <summary>
    /// El puntero cambia segÃºn lo que se vaya a hacer: marcador o lÃ¡piz con la punta del color
    /// que se estÃ¡ usando, cruz para marcar zonas y mano para arrastrar.
    /// </summary>
    private void ActualizarCursor()
    {
        if (ManoActiva)
        {
            Cursor = System.Windows.Input.Cursors.SizeAll;
            return;
        }

        var modelo = Modelo;

        if (AnnotationTool == "Highlight")
        {
            Cursor = PiDF.App.Shell.ToolCursor.Marcador(modelo?.HighlightColor);
            return;
        }

        if (AnnotationTool == "Note")
        {
            Cursor = PiDF.App.Shell.ToolCursor.Sobre();
            return;
        }

        if (IsInkTool)
        {
            Cursor = PiDF.App.Shell.ToolCursor.Lapiz(modelo?.InkColor);
            return;
        }

        Cursor = !string.IsNullOrEmpty(AnnotationTool) || IsSelectionEnabled || IsImageMoveEnabled
            ? System.Windows.Input.Cursors.Cross
            : System.Windows.Input.Cursors.Arrow;
    }

    /// <summary>El modelo de la ventana, si estÃ¡ disponible.</summary>
    private PiDF.App.ViewModels.MainViewModel? Modelo
        => Window.GetWindow(this)?.DataContext as PiDF.App.ViewModels.MainViewModel;

    /// <summary>
    /// Si el clic cae en una esquina del objeto seleccionado, empieza a cambiarle el tamaÃ±o.
    /// </summary>
    private bool EmpezarCambioDeTamano(System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_objetoFijado.IsEmpty)
        {
            return false;
        }

        var punto = e.GetPosition(this);
        var indice = 0;

        foreach (var esquina in EsquinasDe(_objetoFijado))
        {
            var cerca = Math.Abs(punto.X - esquina.X) <= EsquinaRadio + 2
                && Math.Abs(punto.Y - esquina.Y) <= EsquinaRadio + 2;

            if (cerca)
            {
                _esquinaActiva = indice;
                _rectAlEmpezarTamano = _objetoFijado;
                _puntoAlEmpezarTamano = punto;
                _objectRect = _objetoFijado;
                _objectOffset = default;
                Cursor = System.Windows.Input.Cursors.SizeNWSE;
                CaptureMouse();
                Traza($"tamano empieza esquina={indice}");
                InvalidateVisual();
                e.Handled = true;
                return true;
            }

            indice++;
        }

        return false;
    }

    /// <summary>Mensaje con el estado del modo mano, para la traza.</summary>
    private string EstadoMano    {
        get
        {
            var modelo = Window.GetWindow(this)?.DataContext as PiDF.App.ViewModels.MainViewModel;
            return $"dp={IsHandTool} modelo={modelo?.IsHandMode.ToString() ?? "null"} ventana={(Window.GetWindow(this) is null ? "no" : "si")}";
        }
    }

    /// <summary>
    /// Herramienta de mano: si hay un objeto bajo el cursor se prepara para arrastrarlo y se
    /// dibuja su contorno. Aunque el contorno no se localice, el arrastre se aplica igual: el
    /// motor busca el objeto al soltar con el punto donde se pulsÃ³.
    /// </summary>
    private void EmpezarArrastreObjeto(System.Windows.Input.MouseButtonEventArgs e)    {
        var punto = e.GetPosition(this);
        var zoom = Zoom <= 0 ? 1 : Zoom;

        _handObject = -1;
        _objectRect = Rect.Empty;
        _objectOffset = default;
        _handStart = (punto.X / zoom, punto.Y / zoom);

        if (Session is { } session && PageIndex >= 0 && PageIndex < session.PageCount)
        {
            var encontrado = session.FindHit(PageIndex, punto.X / zoom, punto.Y / zoom);

            if (encontrado.Kind != PdfStamping.HitKind.None)
            {
                var alto = session.Pages[PageIndex].Height;

                _handObject = encontrado.Index;
                _objectRect = new Rect(
                    encontrado.Left * zoom,
                    (alto - encontrado.Top) * zoom,
                    Math.Max(1, (encontrado.Right - encontrado.Left) * zoom),
                    Math.Max(1, (encontrado.Top - encontrado.Bottom) * zoom));

                // Se recuerda para poder estirarlo despuÃ©s con las esquinas.
                _objetoFijado = _objectRect;
                _objetoFijadoPunto = new Point(punto.X / zoom, punto.Y / zoom);

                HandStatusChanged?.Invoke(
                    this,
                    encontrado.Kind == PdfStamping.HitKind.Annotation
                        ? "Agarraste una anotaciÃ³n (firma, nota o marca). SuÃ©ltala donde quieras."
                        : "Agarraste un objeto de la pÃ¡gina. SuÃ©ltalo donde quieras.");

                Traza($"agarre tipo={encontrado.Kind} indice={encontrado.Index} rect=({encontrado.Left:0},{encontrado.Bottom:0},{encontrado.Right:0},{encontrado.Top:0})");
            }
            else
            {
                Traza("agarre vacio");
                _objetoFijado = Rect.Empty;
                HandStatusChanged?.Invoke(this, "AquÃ­ no hay nada que agarrar: prueba justo encima de la imagen, la firma o el recuadro.");
            }
        }

        _handOrigin = punto;
        _handDragging = true;
        Cursor = System.Windows.Input.Cursors.SizeAll;
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }
    /// <summary>SelecciÃ³n de texto: arrastrar para marcar, doble clic para una palabra.</summary>
    private void SelectText(System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_layout is null)
        {
            EnsureTextLayout();
            return;
        }

        var point = e.GetPosition(this);
        var index = IndexAt(point);
        if (index < 0)
        {
            if (e.ClickCount == 1)
            {
                TextSelectionChanged?.Invoke(this, new PageTextSelectionEventArgs(PageIndex, 0, 0));
            }

            return;
        }

        if (e.ClickCount >= 2)
        {
            var word = _layout.WordAt(index);
            _textoInicio = word.Start;
            _textoLongitud = word.Length;

            TextSelectionChanged?.Invoke(
                this,
                new PageTextSelectionEventArgs(PageIndex, word.Start, word.Length));

            // Doble clic con una herramienta de marca: se marca la palabra entera.
            if (EsHerramientaDeTexto && word.Length > 0)
            {
                var cajas = _layout.RectanglesByLine(word.Start, word.Length);
                if (cajas.Count > 0)
                {
                    TextMarkRequested?.Invoke(this, new PageTextMarkEventArgs(PageIndex, cajas));
                }
            }

            e.Handled = true;
            return;
        }

        _textAnchor = index;
        _selecting = true;
        CaptureMouse();
        ReportSelection(index, index);
        e.Handled = true;
    }

    private int IndexAt(Point dip)
    {
        var zoom = Zoom <= 0 ? 1 : Zoom;
        return _layout?.IndexAt(dip.X / zoom, dip.Y / zoom) ?? -1;
    }


    private void ReportSelection(int anchor, int focus)
    {
        var start = Math.Min(anchor, focus);
        var end = Math.Max(anchor, focus) + 1;
        _textoInicio = start;
        _textoLongitud = Math.Max(0, end - start);

        TextSelectionChanged?.Invoke(
            this,
            new PageTextSelectionEventArgs(PageIndex, start, _textoLongitud));
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _raton = e.GetPosition(this);

        if (!_handDragging && _esquinaActiva < 0 && !_dragging && !_selecting && !_areaDragging)
        {
            ActualizarCursor();
        }

        if (_areaDragging)
        {
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                return;
            }

            _areaOffset = e.GetPosition(this) - _areaOrigin;
            InvalidateVisual();
            return;
        }

        if (AnnotationTool == "Note")
        {
            InvalidateVisual();
        }

        if (_esquinaActiva >= 0 && !_rectAlEmpezarTamano.IsEmpty)
        {
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                return;
            }

            var actual = e.GetPosition(this);
            var dx = actual.X - _puntoAlEmpezarTamano.X;
            var dy = actual.Y - _puntoAlEmpezarTamano.Y;

            var aLaIzquierda = _esquinaActiva is 0 or 2;
            var haciaArriba = _esquinaActiva is 0 or 1;

            var ancho = Math.Max(10, _rectAlEmpezarTamano.Width + (aLaIzquierda ? -dx : dx));
            var alto = Math.Max(10, _rectAlEmpezarTamano.Height + (haciaArriba ? -dy : dy));

            // El motor estira desde el centro: el recuadro se mueve igual.
            var centroX = _rectAlEmpezarTamano.Left + (_rectAlEmpezarTamano.Width / 2);
            var centroY = _rectAlEmpezarTamano.Top + (_rectAlEmpezarTamano.Height / 2);

            _objectRect = new Rect(centroX - (ancho / 2), centroY - (alto / 2), ancho, alto);
            InvalidateVisual();
            return;
        }

        if (_handDragging && _handOrigin is { } origen)
        {
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                return;
            }

            _objectOffset = e.GetPosition(this) - origen;
            InvalidateVisual();
            return;
        }

        if (_selecting)
        {
            if (_layout is null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                return;
            }

            var index = IndexAt(e.GetPosition(this));
            if (index >= 0 && index != _textAnchor)
            {
                ReportSelection(_textAnchor, index);
            }

            return;
        }

        if (!_dragging || _dragOrigin is null)
        {
            return;
        }

        var current = e.GetPosition(this);

        if (_imageDragging)
        {
            _objectOffset = current - (_handOrigin ?? current);
        }

        if (_stroke is not null)
        {
            if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed)
            {
                return;
            }

            var anterior = _stroke[^1];
            if (Math.Abs(current.X - anterior.X) + Math.Abs(current.Y - anterior.Y) >= 1.5)
            {
                _stroke.Add(current);
                InvalidateVisual();
            }

            return;
        }

        var left = Math.Max(0, Math.Min(_dragOrigin.Value.X, current.X));
        var top = Math.Max(0, Math.Min(_dragOrigin.Value.Y, current.Y));
        var right = Math.Min(ActualWidth, Math.Max(_dragOrigin.Value.X, current.X));
        var bottom = Math.Min(ActualHeight, Math.Max(_dragOrigin.Value.Y, current.Y));

        _selection = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        InvalidateVisual();
    }

    private void OnMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_areaDragging)
        {
            _areaDragging = false;
            ReleaseMouseCapture();

            var zoomZona = Zoom <= 0 ? 1 : Zoom;
            var dx = _areaOffset.X / zoomZona;
            var dy = _areaOffset.Y / zoomZona;

            _areaOffset = default;
            Cursor = System.Windows.Input.Cursors.Arrow;
            InvalidateVisual();

            if (Math.Abs(dx) >= 1 || Math.Abs(dy) >= 1)
            {
                MarkedAreaMoveRequested?.Invoke(this, new PageAreaMoveEventArgs(PageIndex, dx, dy));
            }

            e.Handled = true;
            return;
        }

        if (_esquinaActiva >= 0)
        {
            var factorX = _objectRect.Width / Math.Max(1, _rectAlEmpezarTamano.Width);
            var factorY = _objectRect.Height / Math.Max(1, _rectAlEmpezarTamano.Height);

            _esquinaActiva = -1;
            _rectAlEmpezarTamano = Rect.Empty;
            ReleaseMouseCapture();
            Cursor = System.Windows.Input.Cursors.Hand;

            if (Math.Abs(factorX - 1) > 0.01 || Math.Abs(factorY - 1) > 0.01)
            {
                _objetoFijado = _objectRect;
                _objectRect = Rect.Empty;
                InvalidateVisual();

                Traza($"tamano aplica fx={factorX:0.##} fy={factorY:0.##}");
                ObjectResizeRequested?.Invoke(
                    this,
                    new PageObjectResizeEventArgs(
                        PageIndex,
                        _handObject ?? -1,
                        _objetoFijadoPunto.X,
                        _objetoFijadoPunto.Y,
                        factorX,
                        factorY));

                return;
            }

            _objectRect = Rect.Empty;
            InvalidateVisual();
            HandStatusChanged?.Invoke(this, "No cambiaste el tamaÃ±o: arrastra una esquina del recuadro.");
            return;
        }

        if (_handDragging)
        {
            _handDragging = false;
            _handOrigin = null;
            ReleaseMouseCapture();
            Cursor = System.Windows.Input.Cursors.Hand;

            var desplazamiento = _objectOffset;
            _objectOffset = default;

            if ((Math.Abs(desplazamiento.X) >= 3 || Math.Abs(desplazamiento.Y) >= 3))
            {
                var zoomObjeto = Zoom <= 0 ? 1 : Zoom;
                _objectRect = Rect.Empty;

                // El objeto ya no estÃ¡ donde estaba: las esquinas lo acompaÃ±an.
                if (!_objetoFijado.IsEmpty)
                {
                    _objetoFijado = new Rect(
                        _objetoFijado.X + desplazamiento.X,
                        _objetoFijado.Y + desplazamiento.Y,
                        _objetoFijado.Width,
                        _objetoFijado.Height);

                    _objetoFijadoPunto = new Point(
                        _objetoFijadoPunto.X + (desplazamiento.X / zoomObjeto),
                        _objetoFijadoPunto.Y + (desplazamiento.Y / zoomObjeto));
                }

                InvalidateVisual();

                Traza($"suelta y aplica dx={desplazamiento.X:0} dy={desplazamiento.Y:0}");
                ObjectMoveRequested?.Invoke(
                    this,
                    new PageObjectEventArgs(PageIndex, _handObject ?? -1, desplazamiento.X / zoomObjeto, desplazamiento.Y / zoomObjeto, _handStart.X, _handStart.Y));
                return;
            }

            Traza($"suelta sin mover dx={desplazamiento.X:0} dy={desplazamiento.Y:0}");
            HandStatusChanged?.Invoke(this, "No moviste el ratÃ³n: para mover, arrastra sin soltar y luego suelta.");

            InvalidateVisual();
            return;
        }

        if (_selecting)
        {
            _selecting = false;
            ReleaseMouseCapture();

            // Con resaltar, subrayar o tachar: se marca justo el texto seleccionado.
            if (EsHerramientaDeTexto && _textoLongitud > 0 && _layout is not null)
            {
                var cajas = _layout.RectanglesByLine(_textoInicio, _textoLongitud);
                if (cajas.Count > 0)
                {
                    TextMarkRequested?.Invoke(this, new PageTextMarkEventArgs(PageIndex, cajas));
                }
            }

            return;
        }

        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        var origenArrastre = _dragOrigin;
        _dragOrigin = null;
        ReleaseMouseCapture();

        if (_imageDragging)
        {
            _imageDragging = false;
            _selection = Rect.Empty;
            _objectRect = Rect.Empty;
            _handOrigin = null;
            InvalidateVisual();

            var zoomActual = Zoom <= 0 ? 1 : Zoom;
            var desplazamiento = _objectOffset;
            _objectOffset = default;

            if (origenArrastre is { } desde
                && (Math.Abs(desplazamiento.X) >= 1 || Math.Abs(desplazamiento.Y) >= 1))
            {
                ImageMoveRequested?.Invoke(
                    this,
                    new PageImageMoveEventArgs(
                        PageIndex,
                        desde.X / zoomActual,
                        desde.Y / zoomActual,
                        desplazamiento.X / zoomActual,
                        desplazamiento.Y / zoomActual));
            }

            return;
        }

        if (_stroke is not null)
        {
            var trazo = _stroke;
            _stroke = null;
            _selection = Rect.Empty;
            InvalidateVisual();

            const double minimoDip = 3;
            var anchoTrazo = trazo.Max(p => p.X) - trazo.Min(p => p.X);
            var altoTrazo = trazo.Max(p => p.Y) - trazo.Min(p => p.Y);

            if (trazo.Count >= 2 && (anchoTrazo >= minimoDip || altoTrazo >= minimoDip))
            {
                InkRequested?.Invoke(
                    this,
                    new PageInkEventArgs(PageIndex, trazo.Select(p => (p.X, p.Y)).ToList()));
            }

            return;
        }

        const double minimumDip = 6;
        if (_selection.Width < minimumDip || _selection.Height < minimumDip)
        {
            var centro = new Point(
                _selection.X + (_selection.Width / 2),
                _selection.Y + (_selection.Height / 2));

            var zoomClic = Zoom <= 0 ? 1 : Zoom;
            _selection = Rect.Empty;
            InvalidateVisual();
            SelectionCleared?.Invoke(this, EventArgs.Empty);

            // Un clic suelto sirve para colocar cosas (por ejemplo la firma estampada).
            PageClicked?.Invoke(
                this,
                new PageContextEventArgs(PageIndex, centro.X / zoomClic, centro.Y / zoomClic, centro));

            return;
        }

        InvalidateVisual();

        var zoom = Zoom <= 0 ? 1 : Zoom;
        var seleccion = new PageSelectionEventArgs(
            PageIndex,
            _selection.X / zoom,
            _selection.Y / zoom,
            _selection.Width / zoom,
            _selection.Height / zoom);

        if (_annotating)
        {
            _annotating = false;
            _selection = Rect.Empty;
            InvalidateVisual();
            AnnotationRequested?.Invoke(this, seleccion);
            return;
        }

        SelectionCompleted?.Invoke(this, seleccion);
    }

    /// <summary>Quita la zona marcada.</summary>
    public void ClearSelection()
    {
        if (_selection.IsEmpty)
        {
            return;
        }

        _selection = Rect.Empty;
        InvalidateVisual();
    }

    private static void OnSelectionEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;
        presenter.ActualizarCursor();

        // El marco de la selecciÃ³n se queda a la vista despuÃ©s de soltar: es lo que el usuario
        // acaba de seleccionar y sobre lo que va a actuar.
    }

    private static void OnImageMoveEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PdfPagePresenter)d).ActualizarCursor();

    private static void OnHandToolChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;
        presenter.ActualizarCursor();

        if (e.NewValue is not true)
        {
            presenter._handObject = null;
            presenter._objectRect = Rect.Empty;
            presenter._handDragging = false;
            presenter.InvalidateVisual();
        }
    }

    private static void OnAnnotationToolChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;
        presenter.ActualizarCursor();

        // Marcar texto necesita el texto medido: se pide ya para que el primer arrastre sirva.
        if (e.NewValue is "Highlight" or "Underline" or "StrikeOut")
        {
            presenter.EnsureTextLayout();
        }
    }

    private static Pen CreateObjectPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0xFF));
        brush.Freeze();
        var pen = new Pen(brush, 1.6)
        {
            DashStyle = new DashStyle([5, 3], 0),
        };

        pen.Freeze();
        return pen;
    }

    private static void OnPageIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;
        presenter._layout = null;
        presenter._layoutTask = null;
        presenter._layoutPageIndex = -1;
        presenter._pendingFocus = null;
        presenter.EnsureTextLayout();
        presenter.InvalidateVisual();
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachScrollViewer();
        EnsureTextLayout();
        InvalidateVisual();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e) => DetachScrollViewer();

    private void OnTileAvailable(object? sender, RenderResult result)
    {
        if (result.Key.SessionId != Session?.Id || result.Key.PageIndex != PageIndex)
        {
            return;
        }

        _pending.RemoveWhere(key =>
            key.SessionId == result.Key.SessionId
            && key.PageIndex == result.Key.PageIndex
            && key.TileX == result.Key.TileX
            && key.TileY == result.Key.TileY);

        if (result.Key.ScaleMilli == _tileScaleMilli)
        {
            InvalidateVisual();
        }
    }

    private Rect GetVisibleRect(double pageWidth, double pageHeight)
    {
        var scrollViewer = _scrollViewer;
        if (scrollViewer is null)
        {
            return new Rect(0, 0, pageWidth, pageHeight);
        }

        var origin = TransformToAncestor(scrollViewer).Transform(new Point(0, 0));
        var page = new Rect(origin.X, origin.Y, pageWidth, pageHeight);
        page.Intersect(new Rect(0, 0, scrollViewer.ViewportWidth, scrollViewer.ViewportHeight));

        if (page.IsEmpty)
        {
            return Rect.Empty;
        }

        page.Offset(-origin.X, -origin.Y);
        return page;
    }

    private void AttachScrollViewer()
    {
        if (_scrollViewer is not null)
        {
            return;
        }

        DependencyObject? current = this;
        while (current is not null)
        {
            if (current is ScrollViewer viewer)
            {
                _scrollViewer = viewer;
                viewer.ScrollChanged += OnScrollChanged;
                viewer.SizeChanged += OnViewportSizeChanged;
                return;
            }

            current = VisualTreeHelper.GetParent(current);
        }
    }

    private void DetachScrollViewer()
    {
        if (_scrollViewer is null)
        {
            return;
        }

        _scrollViewer.ScrollChanged -= OnScrollChanged;
        _scrollViewer.SizeChanged -= OnViewportSizeChanged;
        _scrollViewer = null;
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e) => InvalidateVisual();

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e) => InvalidateVisual();

    private static void OnSessionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var presenter = (PdfPagePresenter)d;

        if (e.OldValue is PdfDocumentSession oldSession)
        {
            oldSession.TileRendered -= presenter.OnTileAvailable;
        }

        if (e.NewValue is PdfDocumentSession newSession)
        {
            newSession.TileRendered += presenter.OnTileAvailable;
        }

        presenter._pending.Clear();
        presenter._layout = null;
        presenter._layoutTask = null;
        presenter._layoutPageIndex = -1;
        presenter._pendingFocus = null;
        presenter.EnsureTextLayout();
        presenter.InvalidateMeasure();
        presenter.InvalidateVisual();
    }

    private static Pen CreateBorderPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x2A, 0x2E, 0x38));
        brush.Freeze();
        var pen = new Pen(brush, 1);
        pen.Freeze();
        return pen;
    }

    private static SolidColorBrush CreateSelectionFill()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x38, 0x2F, 0x6B, 0xFF));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush CreateBrush(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen CreateInkPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xC2, 0x18, 0x5B));
        brush.Freeze();
        var pen = new Pen(brush, 2.5)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        return pen;
    }

    private static Pen CreateSelectionPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0xFF));
        brush.Freeze();
        var pen = new Pen(brush, 1.5)
        {
            DashStyle = new DashStyle([4, 3], 0),
        };
        pen.Freeze();
        return pen;
    }

    /// <summary>Contorno de la zona marcada, para ver quÃ© bloque se va a mover.</summary>
    private static Pen CreateMarkedAreaPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x4C, 0xD1, 0x37));
        brush.Freeze();

        var pen = new Pen(brush, 1.5)
        {
            DashStyle = new DashStyle([6, 3], 0),
        };

        pen.Freeze();
        return pen;
    }
}
/// <summary>
/// Describe la pÃ¡gina para los lectores de pantalla: tipo documento, nombre y ayuda.
/// </summary>
internal sealed class PdfPageAutomationPeer(PdfPagePresenter owner) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Document;

    protected override string GetClassNameCore() => "PdfPage";

    protected override string GetHelpTextCore() =>
        "PÃ¡gina del documento. Usa las flechas para desplazarte y Ctrl+RePÃ¡g o Ctrl+AvPÃ¡g para cambiar de pÃ¡gina.";
}
