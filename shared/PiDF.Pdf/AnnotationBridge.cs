using System.Globalization;
using PiDF.Annotations;
using PiDF.Pdfium;

namespace PiDF.Pdf;

/// <summary>
/// Lleva las anotaciones del modelo al PDF: convierte el color y el tipo, y las escribe
/// en la página que toca. Es el punto único que usan la interfaz y la línea de comandos.
/// </summary>
public static class AnnotationBridge
{
    /// <summary>Convierte una anotación del modelo en lo que entiende el motor.</summary>
    public static PdfAnnotSpec ToSpec(Annotation annotation, double borderWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        var (rojo, verde, azul) = DescomponerColor(annotation.Color);

        IReadOnlyList<(double X, double Y)>? trazo = annotation.Points.Count > 0
            ? annotation.Points.Select(p => (p.X, p.Y)).ToList()
            : null;

        return new PdfAnnotSpec(
            annotation.PdfSubtype,
            annotation.Rect.Left,
            annotation.Rect.Bottom,
            annotation.Rect.Right,
            annotation.Rect.Top,
            rojo,
            verde,
            azul,
            (byte)Math.Clamp(Math.Round(annotation.Opacity * 255), 0, 255),
            annotation.Contents,
            trazo,
            annotation.Author,
            false,
            borderWidth);
    }

    /// <summary>
    /// Escribe todas las anotaciones en el documento. Devuelve cuántas se pudieron
    /// escribir; las de páginas que no existen se descartan.
    /// </summary>
    public static int Apply(
        PdfiumDocument document,
        IEnumerable<Annotation> annotations,
        double borderWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(annotations);

        var escritas = 0;
        var abiertas = new Dictionary<int, PdfiumPage>();

        try
        {
            foreach (var anotacion in annotations)
            {
                if (anotacion.Page < 0 || anotacion.Page >= document.PageCount)
                {
                    continue;
                }

                if (!abiertas.TryGetValue(anotacion.Page, out var pagina))
                {
                    pagina = document.LoadPage(anotacion.Page);
                    abiertas[anotacion.Page] = pagina;
                }

                if (pagina.AddAnnotation(ToSpec(anotacion, borderWidth)))
                {
                    escritas++;
                }
            }
        }
        finally
        {
            foreach (var pagina in abiertas.Values)
            {
                pagina.Dispose();
            }
        }

        return escritas;
    }

    /// <summary>
    /// Lee todas las anotaciones del documento como anotaciones del modelo. Cada trazo de una
    /// firma se devuelve como una anotación de tinta independiente, que es como viaja en XFDF.
    /// </summary>
    public static IReadOnlyList<Annotation> Read(PdfiumDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var result = new List<Annotation>();

        for (var index = 0; index < document.PageCount; index++)
        {
            using var pagina = document.LoadPage(index);

            foreach (var data in pagina.ReadAnnotations())
            {
                var kind = Annotation.KindFromXfdf(data.Subtype);
                if (kind is not { } annotationKind)
                {
                    continue;
                }

                var color = $"#{data.Red:X2}{data.Green:X2}{data.Blue:X2}";
                var opacity = data.Alpha / 255.0;

                if (data.Ink is { Count: > 0 } strokes)
                {
                    foreach (var stroke in strokes)
                    {
                        if (stroke.Count < 2)
                        {
                            continue;
                        }

                        result.Add(new Annotation
                        {
                            Page = index,
                            Kind = AnnotationKind.Ink,
                            Rect = BoundsOf(stroke),
                            Points = stroke.Select(point => new AnnotationPoint(point.X, point.Y)).ToArray(),
                            Color = color,
                            Opacity = opacity,
                            Contents = data.Contents,
                            Author = data.Author,
                        });
                    }

                    continue;
                }

                result.Add(new Annotation
                {
                    Page = index,
                    Kind = annotationKind,
                    Rect = new AnnotationRect(data.Left, data.Bottom, data.Right, data.Top),
                    Color = color,
                    Opacity = opacity,
                    Contents = data.Contents,
                    Author = data.Author,
                });
            }
        }

        return result;
    }

    private static AnnotationRect BoundsOf(IReadOnlyList<(double X, double Y)> points)
    {
        var left = points.Min(point => point.X);
        var right = points.Max(point => point.X);
        var bottom = points.Min(point => point.Y);
        var top = points.Max(point => point.Y);

        return new AnnotationRect(left, bottom, Math.Max(right, left + 1), Math.Max(top, bottom + 1));
    }

    /// <summary>#RRGGBB (o #AARRGGBB) a sus tres componentes.</summary>
    public static (byte Rojo, byte Verde, byte Azul) DescomponerColor(string color)    {
        var limpio = (color ?? string.Empty).Trim().TrimStart('#');

        if (limpio.Length == 8)
        {
            limpio = limpio[2..];
        }

        if (limpio.Length != 6
            || !byte.TryParse(limpio[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rojo)
            || !byte.TryParse(limpio[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var verde)
            || !byte.TryParse(limpio[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var azul))
        {
            // Si el color no se entiende, se usa el amarillo de resaltado de siempre.
            return (255, 212, 0);
        }

        return (rojo, verde, azul);
    }
}
