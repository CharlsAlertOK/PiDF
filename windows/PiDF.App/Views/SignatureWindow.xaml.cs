using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using PiDF.Annotations;
using PiDF.App.Services;

namespace PiDF.App.Views;

/// <summary>Deja dibujar una firma y devuelve los trazos tal cual se dibujaron.</summary>
public partial class SignatureWindow : Window
{
    private (double Width, double Height) _savedSize = (620, 200);

    public SignatureWindow()
    {
        InitializeComponent();

        Canvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = Colors.Black,
            Width = 2.6,
            Height = 2.6,
            FitToCurve = true,
            StylusTip = StylusTip.Ellipse,
        };

        var saved = SignatureStore.Load();
        if (saved is { Count: > 0 })
        {
            ReuseButton.Visibility = Visibility.Visible;
            _savedSize = SignatureStore.LoadSize();
            HintText.Text = "Hay una firma guardada. Puedes reutilizarla o dibujar otra.";
        }
        else
        {
            HintText.Text = "Consejo: firma dentro del recuadro; se escala para caber en la página.";
        }
    }

    /// <summary>Tamaño del lienzo donde se dibujó, para escalar los trazos.</summary>
    public (double Width, double Height) CanvasSize => (Canvas.ActualWidth > 0 ? Canvas.ActualWidth : Canvas.Width, Canvas.ActualHeight > 0 ? Canvas.ActualHeight : Canvas.Height);

    /// <summary>Trazos dibujados, en coordenadas del lienzo (origen arriba a la izquierda).</summary>
    public IReadOnlyList<AnnotationPoint>[] Strokes => ReadStrokes(Canvas.Strokes);

    /// <summary>Si la firma debe guardarse para la próxima vez.</summary>
    public bool Remember => RememberCheck.IsChecked == true;

    private static IReadOnlyList<AnnotationPoint>[] ReadStrokes(StrokeCollection strokes) =>
        strokes
            .Where(stroke => stroke.StylusPoints.Count > 1)
            .Select(stroke => (IReadOnlyList<AnnotationPoint>)stroke.StylusPoints
                .Select(point => new AnnotationPoint(point.X, point.Y))
                .ToArray())
            .ToArray();

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Canvas.Strokes.Clear();
        HintText.Text = "Lienzo limpio.";
    }

    private void OnReuse(object sender, RoutedEventArgs e)
    {
        var saved = SignatureStore.Load();
        if (saved is not { Count: > 0 })
        {
            HintText.Text = "No hay ninguna firma guardada.";
            return;
        }

        var scaleX = Canvas.Width / Math.Max(1, _savedSize.Width);
        var scaleY = Canvas.Height / Math.Max(1, _savedSize.Height);

        Canvas.Strokes.Clear();
        foreach (var points in saved)
        {
            var stroke = new Stroke(new StylusPointCollection(
                points.Select(point => new StylusPoint(point.X * scaleX, point.Y * scaleY))));
            stroke.DrawingAttributes = Canvas.DefaultDrawingAttributes.Clone();
            Canvas.Strokes.Add(stroke);
        }

        HintText.Text = "Firma guardada cargada.";
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (Canvas.Strokes.Count == 0)
        {
            HintText.Text = "Dibuja la firma antes de continuar.";
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
