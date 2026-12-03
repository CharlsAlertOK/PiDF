using System.Windows;
using System.Windows.Media;
using PiDF.App.Rendering;

namespace PiDF.App.Controls;

/// <summary>
/// Miniatura de una página. Reutiliza el mismo sistema de teselas del visor con una
/// clave propia (columna negativa), así que no compite con las teselas del documento.
/// </summary>
public sealed class PdfThumbnail : FrameworkElement
{
    private const int ThumbnailColumn = -1;
    private const int ThumbnailRow = -1;
    private const double RequestedWidth = 104;

    public static readonly DependencyProperty SessionProperty = DependencyProperty.Register(
        nameof(Session),
        typeof(PdfDocumentSession),
        typeof(PdfThumbnail),
        new FrameworkPropertyMetadata(
            null,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            OnSessionChanged));

    public static readonly DependencyProperty PageIndexProperty = DependencyProperty.Register(
        nameof(PageIndex),
        typeof(int),
        typeof(PdfThumbnail),
        new FrameworkPropertyMetadata(
            0,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            OnPageIndexChanged));

    private static readonly Pen BorderPen = CreateBorderPen();

    private bool _pending;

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
        if (page.Width <= 0 || page.Height <= 0)
        {
            return new Size(RequestedWidth, RequestedWidth * 1.35);
        }

        return new Size(RequestedWidth, RequestedWidth * page.Height / page.Width);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var session = Session;
        var page = PageGeometry;

        if (session is null || page.Width <= 0 || page.Height <= 0)
        {
            return;
        }

        var width = ActualWidth <= 0 ? RequestedWidth : ActualWidth;
        var height = ActualHeight <= 0 ? RequestedWidth * page.Height / page.Width : ActualHeight;
        var bounds = new Rect(0, 0, width, height);

        drawingContext.DrawRectangle(Brushes.White, BorderPen, bounds);

        var dpi = VisualTreeHelper.GetDpi(this);
        var deviceWidth = Math.Max(1, (int)Math.Round(width * dpi.DpiScaleX));
        var deviceHeight = Math.Max(1, (int)Math.Round(height * dpi.DpiScaleY));
        var scaleMilli = (int)Math.Round(dpi.DpiScaleX * 1000);
        var key = new PdfTileKey(session.Id, PageIndex, scaleMilli, ThumbnailColumn, ThumbnailRow);

        if (PdfDocumentSession.TryGetTile(key, out var image))
        {
            _pending = false;
            drawingContext.DrawImage(image, bounds);
            return;
        }

        if (_pending)
        {
            return;
        }

        _pending = true;
        session.RequestTile(new RenderRequest
        {
            Key = key,
            PageDeviceWidth = deviceWidth,
            PageDeviceHeight = deviceHeight,
            TileX = 0,
            TileY = 0,
            TileWidth = deviceWidth,
            TileHeight = deviceHeight,
            DpiScale = dpi.DpiScaleX,
        });
    }

    private void OnTileAvailable(object? sender, RenderResult result)
    {
        if (result.Key.SessionId != Session?.Id
            || result.Key.PageIndex != PageIndex
            || result.Key.TileX != ThumbnailColumn)
        {
            return;
        }

        _pending = false;
        InvalidateVisual();
    }

    private static void OnSessionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var thumbnail = (PdfThumbnail)d;

        if (e.OldValue is PdfDocumentSession oldSession)
        {
            oldSession.TileRendered -= thumbnail.OnTileAvailable;
        }

        if (e.NewValue is PdfDocumentSession newSession)
        {
            newSession.TileRendered += thumbnail.OnTileAvailable;
        }

        thumbnail._pending = false;
        thumbnail.InvalidateMeasure();
        thumbnail.InvalidateVisual();
    }

    private static void OnPageIndexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var thumbnail = (PdfThumbnail)d;
        thumbnail._pending = false;
        thumbnail.InvalidateMeasure();
        thumbnail.InvalidateVisual();
    }

    private static Pen CreateBorderPen()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3F, 0x4B));
        brush.Freeze();
        var pen = new Pen(brush, 1);
        pen.Freeze();
        return pen;
    }
}
