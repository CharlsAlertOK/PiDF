using System.Globalization;

namespace PiDF.Annotations;

/// <summary>Tipos de anotación que πDF sabe leer y escribir.</summary>
public enum AnnotationKind
{
    Highlight,
    Underline,
    StrikeOut,
    Square,
    Circle,
    Line,
    Arrow,
    Ink,
    Note,
    FreeText,
    Stamp,
}

/// <summary>Rectángulo en puntos PDF (origen abajo a la izquierda, como el propio PDF).</summary>
public readonly record struct AnnotationRect(double Left, double Bottom, double Right, double Top)
{
    public double Width => Right - Left;

    public double Height => Top - Bottom;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Rectángulo que contiene los dos puntos, sin importar el orden.</summary>
    public static AnnotationRect FromPoints(double x1, double y1, double x2, double y2)
        => new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{Left:0.###},{Bottom:0.###},{Right:0.###},{Top:0.###}");

    public static bool TryParse(string? text, out AnnotationRect rect)
    {
        rect = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var partes = text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length != 4)
        {
            return false;
        }

        var numeros = new double[4];
        for (var i = 0; i < 4; i++)
        {
            if (!double.TryParse(partes[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numeros[i]))
            {
                return false;
            }
        }

        rect = new AnnotationRect(numeros[0], numeros[1], numeros[2], numeros[3]);
        return true;
    }
}

/// <summary>Punto suelto de un trazo a mano alzada.</summary>
public readonly record struct AnnotationPoint(double X, double Y);

/// <summary>
/// Una anotación sobre una página. Se guarda en el PDF como anotación real y también
/// puede viajar en un archivo XFDF para intercambiarla con Adobe o Foxit.
/// </summary>
public sealed record Annotation
{
    /// <summary>Identificador estable; sirve para actualizar o borrar la misma anotación.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

    /// <summary>Página, empezando en 0 (como en PDF y XFDF).</summary>
    public int Page { get; init; }

    public AnnotationKind Kind { get; init; }

    public AnnotationRect Rect { get; init; }

    /// <summary>Color en formato <c>#RRGGBB</c>.</summary>
    public string Color { get; init; } = "#FFD400";

    /// <summary>De 0 (invisible) a 1 (opaco).</summary>
    public double Opacity { get; init; } = 1;

    /// <summary>Quién la hizo. Vacío si no se sabe.</summary>
    public string? Author { get; init; }

    /// <summary>El texto del comentario, si lo hay.</summary>
    public string? Contents { get; init; }

    /// <summary>Trazo a mano alzada (solo para <see cref="AnnotationKind.Ink"/>).</summary>
    public IReadOnlyList<AnnotationPoint> Points { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Nombre que usa el PDF para este tipo de anotación.</summary>
    public string PdfSubtype => Kind switch
    {
        AnnotationKind.Highlight => "Highlight",
        AnnotationKind.Underline => "Underline",
        AnnotationKind.StrikeOut => "StrikeOut",
        AnnotationKind.Square => "Square",
        AnnotationKind.Circle => "Circle",
        AnnotationKind.Line => "Line",
        AnnotationKind.Arrow => "Line",
        AnnotationKind.Ink => "Ink",
        AnnotationKind.Note => "Text",
        AnnotationKind.FreeText => "FreeText",
        AnnotationKind.Stamp => "Stamp",
        _ => "Square",
    };

    /// <summary>Nombre que usa XFDF (en minúsculas).</summary>
    public string XfdfName => Kind switch
    {
        AnnotationKind.Highlight => "highlight",
        AnnotationKind.Underline => "underline",
        AnnotationKind.StrikeOut => "strikeout",
        AnnotationKind.Square => "square",
        AnnotationKind.Circle => "circle",
        AnnotationKind.Line => "line",
        AnnotationKind.Arrow => "line",
        AnnotationKind.Ink => "ink",
        AnnotationKind.Note => "text",
        AnnotationKind.FreeText => "freetext",
        AnnotationKind.Stamp => "stamp",
        _ => "square",
    };

    /// <summary>Lee el nombre de XFDF y devuelve el tipo, o <c>null</c> si no se conoce.</summary>
    public static AnnotationKind? KindFromXfdf(string nombre) => nombre.ToLowerInvariant() switch
    {
        "highlight" => AnnotationKind.Highlight,
        "underline" => AnnotationKind.Underline,
        "strikeout" => AnnotationKind.StrikeOut,
        "square" => AnnotationKind.Square,
        "circle" => AnnotationKind.Circle,
        "line" => AnnotationKind.Line,
        "ink" => AnnotationKind.Ink,
        "text" => AnnotationKind.Note,
        "freetext" => AnnotationKind.FreeText,
        "stamp" => AnnotationKind.Stamp,
        _ => null,
    };

    public string Descripcion => Kind switch
    {
        AnnotationKind.Highlight => "Resaltado",
        AnnotationKind.Underline => "Subrayado",
        AnnotationKind.StrikeOut => "Tachado",
        AnnotationKind.Square => "Rectángulo",
        AnnotationKind.Circle => "Círculo",
        AnnotationKind.Line => "Línea",
        AnnotationKind.Arrow => "Flecha",
        AnnotationKind.Ink => "Trazo",
        AnnotationKind.Note => "Nota",
        AnnotationKind.FreeText => "Texto",
        _ => "Sello",
    };
}
