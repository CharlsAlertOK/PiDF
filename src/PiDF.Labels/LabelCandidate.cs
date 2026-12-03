namespace PiDF.Labels;

/// <summary>Cómo se localizó la etiqueta.</summary>
public enum LabelDetectionKind
{
    /// <summary>La página entera ya tiene el tamaño de la etiqueta.</summary>
    WholePage,

    /// <summary>Hay un único bloque de contenido con la proporción de la etiqueta.</summary>
    Content,

    /// <summary>Se localizó separando la hoja por sus zonas en blanco (varias etiquetas).</summary>
    Grid,

    /// <summary>Se localizó como bloque de contenido conectado, ignorando el resto de la hoja.</summary>
    Block,

    /// <summary>Se buscó la ventana con más contenido dentro de la página.</summary>
    Window,
}

/// <summary>Una etiqueta encontrada en el documento.</summary>
public sealed record LabelCandidate
{
    public required int PageIndex { get; init; }

    /// <summary>Región exacta que se recortaría, con la proporción de la etiqueta.</summary>
    public required PdfRect CropRect { get; init; }

    /// <summary>Límites del contenido detectado antes de ajustar la proporción.</summary>
    public required PdfRect InkRect { get; init; }

    public required LabelDetectionKind Kind { get; init; }

    /// <summary>Confianza entre 0 y 1.</summary>
    public required double Confidence { get; init; }

    /// <summary>Proporción del área ocupada por contenido dentro del recorte.</summary>
    public required double InkCoverage { get; init; }

    public string Description => Kind switch
    {
        LabelDetectionKind.WholePage => "Página completa",
        LabelDetectionKind.Content => "Contenido de la página",
        LabelDetectionKind.Grid => "Cuadrícula",
        LabelDetectionKind.Block => "Bloque de contenido",
        _ => "Ventana de contenido",
    };

    public override string ToString()
        => $"Página {PageIndex + 1} · {CropRect} · {Description} · {Confidence:P0}";
}
