using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PiDF.App.Rendering;

namespace PiDF.App.Controls;

/// <summary>
/// Dibuja una página del documento por teselas. Solo pide las teselas visibles,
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
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom),
        typeof(double),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(
            1d,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Activa el modo de selección de zona con el ratón.</summary>
    public static readonly DependencyProperty IsSelectionEnabledProperty = DependencyProperty.Register(
        nameof(IsSelectionEnabled),
        typeof(bool),
        typeof(PdfPagePresenter),
        new FrameworkPropertyMetadata(false, OnSelectionEnabledChanged));

    private static readonly Pen BorderPen = CreateBorderPen();
    private static readonly Brush SelectionFill = CreateSelectionFill();
    private static readonly Pen SelectionPen = CreateSelectionPen();

    private readonly HashSet<PdfTileKey> _pending = [];
    private ScrollViewer? _scrollViewer;
    private int _requestedScaleMilli;
    private Point? _dragOrigin;
    private Rect _selection;
    private bool _dragging;

    public PdfPagePresenter()
    {
        ClipToBounds = true;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
    }

    /// <summary>Se dispara al soltar el ratón con una zona válida, en puntos PDF.</summary>
    public event EventHandler<PageSelectionEventArgs>? SelectionCompleted;

    /// <summary>Se dispara cuando el usuario hace clic sin arrastrar.</summary>
    public event EventHandler? SelectionCleared;

    public bool IsSelectionEnabled
    {
        get => (bool)GetValue(IsSelectionEnabledProperty);
        set => SetValue(IsSelectionEnabledProperty, value);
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

        if (scaleMilli != _requestedScaleMilli)
        {
            _requestedScaleMilli = scaleMilli;
            _pending.Clear();
        }

        var visible = GetVisibleRect(pageWidth, pageHeight);
        if (visible.IsEmpty)
        {
            DrawSelection(drawingContext);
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
                var key = new PdfTileKey(session.Id, PageIndex, scaleMilli, column, row);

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
                    });
                }
            }
        }

        DrawSelection(drawingContext);
    }

    private void DrawSelection(DrawingContext drawingContext)
    {
        if (_selection.IsEmpty || Session is null)
        {
            return;
        }

        drawingContext.DrawRectangle(SelectionFill, SelectionPen, _selection);
    }

    private void OnMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!IsSelectionEnabled || Session is null)
        {
            return;
        }

        _dragOrigin = e.GetPosition(this);
        _selection = new Rect(_dragOrigin.Value, _dragOrigin.Value);
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_dragging || _dragOrigin is null)
        {
            return;
        }

        var current = e.GetPosition(this);

        var left = Math.Max(0, Math.Min(_dragOrigin.Value.X, current.X));
        var top = Math.Max(0, Math.Min(_dragOrigin.Value.Y, current.Y));
        var right = Math.Min(ActualWidth, Math.Max(_dragOrigin.Value.X, current.X));
        var bottom = Math.Min(ActualHeight, Math.Max(_dragOrigin.Value.Y, current.Y));

        _selection = new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
        InvalidateVisual();
    }

    private void OnMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _dragOrigin = null;
        ReleaseMouseCapture();

        const double minimumDip = 6;
        if (_selection.Width < minimumDip || _selection.Height < minimumDip)
        {
            _selection = Rect.Empty;
            InvalidateVisual();
            SelectionCleared?.Invoke(this, EventArgs.Empty);
            return;
        }

        InvalidateVisual();

        var zoom = Zoom <= 0 ? 1 : Zoom;
        SelectionCompleted?.Invoke(
            this,
            new PageSelectionEventArgs(
                PageIndex,
                _selection.X / zoom,
                _selection.Y / zoom,
                _selection.Width / zoom,
                _selection.Height / zoom));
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
        var enabled = e.NewValue is true;
        presenter.Cursor = enabled ? System.Windows.Input.Cursors.Cross : null;

        if (!enabled)
        {
            presenter.ClearSelection();
        }
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        AttachScrollViewer();
        InvalidateVisual();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e) => DetachScrollViewer();

    private void OnTileAvailable(object? sender, RenderResult result)
    {
        if (result.Key.SessionId != Session?.Id || result.Key.PageIndex != PageIndex)
        {
            return;
        }

        _pending.Remove(result.Key);

        if (result.Key.ScaleMilli == _requestedScaleMilli)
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
}
