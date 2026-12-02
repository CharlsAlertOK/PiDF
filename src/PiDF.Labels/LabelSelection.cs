using PiDF.Labels;

namespace PiDF.Labels;

/// <summary>
/// Convierte una zona arrastrada por el usuario en el recorte definitivo.
/// Es lógica pura para poder probarla sin interfaz.
/// </summary>
public static class LabelSelection
{
    /// <summary>
    /// Ajusta la zona arrastrada al recorte final.
    /// </summary>
    /// <param name="drag">Zona marcada con el ratón, en puntos y con origen arriba a la izquierda.</param>
    /// <param name="labelSize">Tamaño de etiqueta que define la proporción final.</param>
    /// <param name="snapToLabel">Si es verdadero se expande hasta la proporción exacta.</param>
    /// <param name="pageWidth">Ancho de la página en puntos.</param>
    /// <param name="pageHeight">Alto de la página en puntos.</param>
    public static PdfRect Resolve(
        PdfRect drag,
        LabelSize labelSize,
        bool snapToLabel,
        double pageWidth,
        double pageHeight)
    {
        if (drag.IsEmpty || pageWidth <= 0 || pageHeight <= 0)
        {
            return default;
        }

        // Nunca se sale de la página: se recorta el excedente sin deformar la zona.
        var page = new PdfRect(0, 0, pageWidth, pageHeight);
        var clipped = drag.Intersect(page);
        if (clipped.IsEmpty)
        {
            return default;
        }

        if (!snapToLabel || labelSize.Aspect <= 0)
        {
            return clipped;
        }

        var target = labelSize.Aspect;

        // Un arrastre cuadrado o vertical se trata como etiqueta vertical; solo
        // cuando es claramente más ancho que alto se usa la versión apaisada.
        var aspect = clipped.Aspect > 1 ? 1 / target : target;

        var expanded = clipped.FitToAspect(aspect);

        if (expanded.X < 0 || expanded.Y < 0 || expanded.Right > pageWidth || expanded.Bottom > pageHeight)
        {
            expanded = expanded.ShrinkToAspect(aspect, pageWidth, pageHeight);
        }

        return expanded.ClampTo(pageWidth, pageHeight);
    }
}
