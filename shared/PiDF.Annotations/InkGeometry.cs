namespace PiDF.Annotations;

/// <summary>Un punto dibujado a mano, en coordenadas de la superficie donde se dibujó.</summary>
public readonly record struct InkPoint(double X, double Y);

/// <summary>
/// Convierte trazos dibujados a mano (con el ratón o el dedo, origen arriba a la
/// izquierda) en anotaciones de tinta dentro de una caja del PDF (origen abajo a la
/// izquierda). Se usa igual en Windows y en Android.
/// </summary>
public static class InkGeometry
{
    /// <summary>
    /// Crea una anotación <see cref="AnnotationKind.Ink"/> por trazo, escalando el dibujo
    /// para que ocupe la caja indicada. Para que no salga deformado, la app calcula la
    /// caja con la misma proporción que los trazos.
    /// </summary>
    /// <param name="pageIndex">Página del documento (base 0).</param>
    /// <param name="strokes">Trazos en coordenadas de la superficie de dibujo.</param>
    /// <param name="left">Borde izquierdo de la caja en puntos del PDF.</param>
    /// <param name="bottom">Borde inferior de la caja en puntos del PDF.</param>
    /// <param name="width">Ancho de la caja en puntos del PDF.</param>
    /// <param name="height">Alto de la caja en puntos del PDF.</param>
    /// <param name="color">Color en formato <c>#RRGGBB</c>.</param>
    public static IReadOnlyList<Annotation> Build(
        int pageIndex,
        IReadOnlyList<IReadOnlyList<InkPoint>> strokes,
        double left,
        double bottom,
        double width,
        double height,
        string color)
    {
        ArgumentNullException.ThrowIfNull(strokes);

        var utiles = new List<IReadOnlyList<InkPoint>>(strokes.Count);
        foreach (var trazo in strokes)
        {
            if (trazo is { Count: > 1 })
            {
                utiles.Add(trazo);
            }
        }

        if (utiles.Count == 0)
        {
            return [];
        }

        var minX = double.MaxValue;
        var maxX = double.MinValue;
        var minY = double.MaxValue;
        var maxY = double.MinValue;

        foreach (var punto in utiles.SelectMany(trazo => trazo))
        {
            minX = Math.Min(minX, punto.X);
            maxX = Math.Max(maxX, punto.X);
            minY = Math.Min(minY, punto.Y);
            maxY = Math.Max(maxY, punto.Y);
        }

        var anchoTrazos = Math.Max(1e-6, maxX - minX);
        var altoTrazos = Math.Max(1e-6, maxY - minY);
        var escalaX = width / anchoTrazos;
        var escalaY = height / altoTrazos;

        var anotaciones = new List<Annotation>(utiles.Count);
        foreach (var trazo in utiles)
        {
            // La Y del PDF crece hacia arriba; la de la pantalla, hacia abajo.
            var puntos = trazo
                .Select(punto => new AnnotationPoint(
                    left + ((punto.X - minX) * escalaX),
                    bottom + ((maxY - punto.Y) * escalaY)))
                .ToList();

            var izquierda = puntos.Min(punto => punto.X);
            var derecha = puntos.Max(punto => punto.X);
            var abajo = puntos.Min(punto => punto.Y);
            var arriba = puntos.Max(punto => punto.Y);

            anotaciones.Add(new Annotation
            {
                Page = pageIndex,
                Kind = AnnotationKind.Ink,
                Rect = new AnnotationRect(
                    izquierda,
                    abajo,
                    Math.Max(derecha, izquierda + 0.5),
                    Math.Max(arriba, abajo + 0.5)),
                Points = puntos,
                Color = color,
            });
        }

        return anotaciones;
    }
}
