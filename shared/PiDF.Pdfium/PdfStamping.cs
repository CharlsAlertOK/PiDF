using System.Globalization;

namespace PiDF.Pdfium;

/// <summary>Dónde se escribe el número dentro de la página.</summary>
public enum PageNumberPosition
{
    BottomCenter,
    BottomRight,
    BottomLeft,
    TopCenter,
    TopRight,
    TopLeft,
}

/// <summary>Cómo se dibuja una marca de agua de texto.</summary>
public sealed record WatermarkOptions
{
    /// <summary>Texto que se repite en el centro de la página.</summary>
    public string Text { get; init; } = "BORRADOR";

    public double FontSize { get; init; } = 72;

    /// <summary>Opacidad entre 0 y 1. Con 0,18 el texto se lee sin tapar el contenido.</summary>
    public double Opacity { get; init; } = 0.18;

    public double RotationDegrees { get; init; } = 45;

    public byte Red { get; init; } = 110;

    public byte Green { get; init; } = 110;

    public byte Blue { get; init; } = 110;

    /// <summary>Páginas donde se aplica (0-based). Vacío o nulo significa todas.</summary>
    public IReadOnlyCollection<int>? Pages { get; init; }
}

/// <summary>Cómo se numeran las páginas. <c>{n}</c> es el número y <c>{total}</c> el total.</summary>
public sealed record PageNumberOptions
{
    public string Format { get; init; } = "{n} / {total}";

    public double FontSize { get; init; } = 10;

    /// <summary>Separación desde el borde, en puntos.</summary>
    public double Margin { get; init; } = 28;

    public PageNumberPosition Position { get; init; } = PageNumberPosition.BottomCenter;

    public byte Red { get; init; } = 70;

    public byte Green { get; init; } = 70;

    public byte Blue { get; init; } = 70;

    /// <summary>Primer número que se escribe. Sirve para continuar una numeración.</summary>
    public int StartAt { get; init; } = 1;
}

/// <summary>Zona de una página cuyo contenido se elimina al redactar.</summary>
/// <param name="PageIndex">Página afectada (0-based).</param>
public readonly record struct RedactionArea(
    int PageIndex,
    double Left,
    double Bottom,
    double Right,
    double Top);

/// <summary>Recuadro marcado sobre la página, con el origen arriba a la izquierda.</summary>
public readonly record struct EditArea(int PageIndex, double Left, double Top, double Right, double Bottom);

/// <summary>
/// Escribe marcas de agua, numeración y redacción sobre un documento existente. Los cambios se
/// hacen sobre una copia: el archivo de origen nunca queda a medias.
/// </summary>
/// <remarks>
/// El contenido nuevo es texto real dentro de la página, así que lo ven todos los lectores y
/// se puede buscar. Las imágenes y las formas no se pueden añadir todavía porque PDFium solo
/// escribe objetos de texto al regenerar el contenido (comprobado con la versión 160); para
/// tapar una zona redactada se usa una anotación rellena, que sí se guarda.
/// </remarks>
public static class PdfStamping
{
    /// <summary>Pone una marca de agua de texto en las páginas indicadas.</summary>
    public static byte[] AddWatermark(byte[] source, WatermarkOptions options, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Text);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.FontSize, 0);

        var alpha = (byte)Math.Clamp(options.Opacity * 255, 0, 255);
        var pages = options.Pages is { Count: > 0 } ? options.Pages : null;

        using var document = PdfiumDocument.Load(source, password);

        for (var index = 0; index < document.PageCount; index++)
        {
            if (pages is not null && !pages.Contains(index))
            {
                continue;
            }

            using var page = document.LoadPage(index);

            // El texto se encoge para que quepa en el ancho útil de la página.
            var fontSize = Math.Min(options.FontSize, page.Width * 0.85 / Math.Max(1, options.Text.Length * 0.5));

            _ = PdfPageContent.AddText(
                page,
                options.Text,
                page.Width / 2,
                page.Height / 2,
                fontSize,
                options.Red,
                options.Green,
                options.Blue,
                alpha,
                options.RotationDegrees);
        }

        return document.SaveBytes();
    }

    /// <summary>Escribe el número de página en el pie (o donde se indique).</summary>
    public static byte[] AddPageNumbers(byte[] source, PageNumberOptions? options = null, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new PageNumberOptions();

        using var document = PdfiumDocument.Load(source, password);
        var total = document.PageCount + options.StartAt - 1;

        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);

            var text = options.Format
                .Replace("{n}", (index + options.StartAt).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{total}", total.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

            var (x, y) = PositionInPage(page, options);

            _ = PdfPageContent.AddText(
                page, text, x, y, options.FontSize, options.Red, options.Green, options.Blue);
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Escribe texto nuevo dentro de un recuadro de la página, sin tocar el que ya había. Si el
    /// recuadro está encima de un texto viejo, primero se tapa con <see cref="Cover"/>: así se
    /// «corrige» un documento sin reescribir su contenido original.
    /// </summary>
    /// <param name="lines">Una entrada por línea; las vacías se saltan.</param>
    /// <returns>El PDF con el texto añadido.</returns>
    public static byte[] WriteText(
        byte[] source,
        EditArea area,
        IReadOnlyList<string> lines,
        double fontSize,
        byte red = 0,
        byte green = 0,
        byte blue = 0,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fontSize, 0);

        using var document = PdfiumDocument.Load(source, password);

        if (area.PageIndex < 0 || area.PageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "La página indicada no existe.");
        }

        using var page = document.LoadPage(area.PageIndex);

        var alto = page.Height;
        var izquierda = Math.Min(area.Left, area.Right);
        var derecha = Math.Max(area.Left, area.Right);
        var arriba = Math.Min(area.Top, area.Bottom);
        var centroX = (izquierda + derecha) / 2;

        // Cada línea baja un renglón; la primera queda pegada al borde de arriba.
        var avance = fontSize * 1.25;
        var renglon = 0;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var centroDesdeArriba = arriba + (fontSize * 0.85) + (renglon * avance);
            var centroY = alto - centroDesdeArriba;

            _ = PdfPageContent.AddText(page, line, centroX, centroY, fontSize, red, green, blue);
            renglon++;
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Tapa un recuadro con un relleno opaco (blanco por defecto). No borra lo que hay debajo:
    /// solo lo oculta, que es lo que hace falta para escribir encima.
    /// </summary>
    public static byte[] Cover(
        byte[] source,
        EditArea area,
        byte red = 255,
        byte green = 255,
        byte blue = 255,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (area.PageIndex < 0 || area.PageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "La página indicada no existe.");
        }

        using var page = document.LoadPage(area.PageIndex);

        var alto = page.Height;
        var izquierda = Math.Min(area.Left, area.Right);
        var derecha = Math.Max(area.Left, area.Right);
        var arriba = Math.Min(area.Top, area.Bottom);
        var abajo = Math.Max(area.Top, area.Bottom);

        _ = PdfPageContent.FillRectangle(
            page,
            izquierda,
            alto - abajo,
            derecha,
            alto - arriba,
            red,
            green,
            blue);

        return document.SaveBytes();
    }

    /// <summary>Qué se pinta sobre la zona marcada.</summary>
    public enum PageMark
    {
        /// <summary>Relleno translúcido que deja leer el texto.</summary>
        Highlight,

        /// <summary>Línea por debajo del texto.</summary>
        Underline,

        /// <summary>Línea que tacha el texto.</summary>
        StrikeOut,

        /// <summary>Borde de un rectángulo, con el color y el grosor indicados.</summary>
        Box,
    }

    /// <summary>
    /// Pinta una marca dentro del contenido de la página: se ve en cualquier lector y no
    /// depende de que el motor genere la apariencia de una anotación.
    /// </summary>
    public static byte[] Mark(
        byte[] source,
        EditArea area,
        PageMark mark,
        byte red,
        byte green,
        byte blue,
        double strokeWidth = 1.5,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (area.PageIndex < 0 || area.PageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(area), "La página indicada no existe.");
        }

        using var page = document.LoadPage(area.PageIndex);

        var alto = page.Height;
        var izquierda = Math.Min(area.Left, area.Right);
        var derecha = Math.Max(area.Left, area.Right);
        var arriba = Math.Min(area.Top, area.Bottom);
        var abajo = Math.Max(area.Top, area.Bottom);

        var abajoPdf = alto - abajo;
        var arribaPdf = alto - arriba;

        var hecho = mark switch
        {
            PageMark.Highlight => PdfPageContent.HighlightArea(
                page, izquierda, abajoPdf, derecha, arribaPdf, red, green, blue),
            PageMark.Box => PdfPageContent.StrokeRectangle(
                page, izquierda, abajoPdf, derecha, arribaPdf, red, green, blue, strokeWidth),
            PageMark.Underline => PdfPageContent.StrokeLine(
                page, izquierda, abajoPdf, derecha, abajoPdf, red, green, blue, strokeWidth),
            _ => PdfPageContent.StrokeLine(
                page,
                izquierda,
                (abajoPdf + arribaPdf) / 2,
                derecha,
                (abajoPdf + arribaPdf) / 2,
                red,
                green,
                blue,
                strokeWidth),
        };

        if (!hecho)
        {
            throw new InvalidOperationException("No se pudo pintar la marca en la página.");
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Pinta la misma marca en varias zonas de una página de golpe. Es lo que necesita
    /// resaltar un texto seleccionado, que ocupa varias líneas y hay que abrir el PDF una vez.
    /// </summary>
    /// <returns>El PDF con las marcas, o el mismo si ninguna zona era válida.</returns>
    public static byte[] MarkMany(
        byte[] source,
        int pageIndex,
        IReadOnlyList<(double Left, double Top, double Right, double Bottom)> areas,
        PageMark mark,
        byte red,
        byte green,
        byte blue,
        double strokeWidth = 1.5,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(areas);

        if (areas.Count == 0)
        {
            return source;
        }

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return source;
        }

        using var page = document.LoadPage(pageIndex);
        var alto = page.Height;
        var pintadas = 0;

        foreach (var area in areas)
        {
            var izquierda = Math.Min(area.Left, area.Right);
            var derecha = Math.Max(area.Left, area.Right);
            var arriba = Math.Min(area.Top, area.Bottom);
            var abajo = Math.Max(area.Top, area.Bottom);

            if (derecha - izquierda < 0.5 || abajo - arriba < 0.5)
            {
                continue;
            }

            var abajoPdf = alto - abajo;
            var arribaPdf = alto - arriba;

            // Marcar dos veces lo mismo no debe apilar capas, pero tampoco borrar lo que ya
            // estaba: a la marca anterior se le quita solo el trozo que se vuelve a pintar.
            if (mark != PageMark.Box)
            {
                RecortarMarcasAnteriores(
                    page, izquierda, abajoPdf, derecha, arribaPdf, red, green, blue, mark, strokeWidth);
            }

            var hecho = PintarMarca(page, izquierda, abajoPdf, derecha, arribaPdf, mark, red, green, blue, strokeWidth);

            if (hecho)
            {
                pintadas++;
            }
        }

        return pintadas == 0 ? source : document.SaveBytes();
    }

    /// <summary>
    /// Pinta una marca en una caja de la página, en coordenadas PDF (cero abajo).
    /// </summary>
    private static bool PintarMarca(
        PdfiumPage page,
        double izquierda,
        double abajo,
        double derecha,
        double arriba,
        PageMark mark,
        byte red,
        byte green,
        byte blue,
        double strokeWidth)
        => mark switch
        {
            PageMark.Highlight => PdfPageContent.HighlightArea(
                page, izquierda, abajo, derecha, arriba, red, green, blue),
            PageMark.Box => PdfPageContent.StrokeRectangle(
                page, izquierda, abajo, derecha, arriba, red, green, blue, strokeWidth),
            PageMark.Underline => PdfPageContent.StrokeLine(
                page, izquierda, abajo, derecha, abajo, red, green, blue, strokeWidth),
            _ => PdfPageContent.StrokeLine(
                page,
                izquierda,
                (abajo + arriba) / 2,
                derecha,
                (abajo + arriba) / 2,
                red,
                green,
                blue,
                strokeWidth),
        };

    /// <summary>
    /// Recorta las marcas anteriores del mismo color que se pisen con la zona nueva: se quita
    /// la capa vieja y se vuelven a pintar solo los trozos que quedan fuera. Así, resaltar una
    /// palabra dentro de una frase ya resaltada no borra la frase ni oscurece la palabra.
    /// </summary>
    private static void RecortarMarcasAnteriores(
        PdfiumPage page,
        double izquierda,
        double abajo,
        double derecha,
        double arriba,
        byte red,
        byte green,
        byte blue,
        PageMark mark,
        double strokeWidth)
    {
        var existentes = PdfPageContent.FindMarksInArea(
            page, izquierda, abajo, derecha, arriba, red, green, blue);

        // De atrás hacia delante: al borrar, los índices que quedan por tratar no cambian.
        foreach (var marca in existentes.OrderByDescending(m => m.Index))
        {
            var esLinea = mark is PageMark.Underline or PageMark.StrikeOut;

            var restos = RestosDeCaja(
                marca.Left, marca.Bottom, marca.Right, marca.Top,
                izquierda, abajo, derecha, arriba,
                esLinea);

            if (!PdfPageContent.RemoveObject(page, marca.Index))
            {
                continue;
            }

            foreach (var resto in restos)
            {
                _ = PintarMarca(page, resto.Left, resto.Bottom, resto.Right, resto.Top, mark, red, green, blue, strokeWidth);
            }
        }
    }

    /// <summary>Los trozos de una caja que quedan fuera de otra (arriba, abajo, izquierda y derecha).</summary>
    private static List<(double Left, double Bottom, double Right, double Top)> RestosDeCaja(
        double marcaIzquierda,
        double marcaAbajo,
        double marcaDerecha,
        double marcaArriba,
        double zonaIzquierda,
        double zonaAbajo,
        double zonaDerecha,
        double zonaArriba,
        bool esLinea)
    {
        const double minimo = 0.6;
        var restos = new List<(double Left, double Bottom, double Right, double Top)>(4);

        // Una raya se recorta solo por los lados: los trozos siguen siendo rayas.
        if (esLinea)
        {
            if (zonaIzquierda - marcaIzquierda >= minimo)
            {
                restos.Add((
                    marcaIzquierda,
                    marcaAbajo,
                    Math.Min(marcaDerecha, zonaIzquierda),
                    marcaArriba));
            }

            if (marcaDerecha - zonaDerecha >= minimo)
            {
                restos.Add((
                    Math.Max(marcaIzquierda, zonaDerecha),
                    marcaAbajo,
                    marcaDerecha,
                    marcaArriba));
            }

            return restos;
        }

        var medioAbajo = Math.Max(marcaAbajo, zonaAbajo);
        var medioArriba = Math.Min(marcaArriba, zonaArriba);

        if (marcaArriba - Math.Max(marcaAbajo, zonaArriba) >= minimo)
        {
            restos.Add((marcaIzquierda, Math.Max(marcaAbajo, zonaArriba), marcaDerecha, marcaArriba));
        }

        if (Math.Min(marcaArriba, zonaAbajo) - marcaAbajo >= minimo)
        {
            restos.Add((marcaIzquierda, marcaAbajo, marcaDerecha, Math.Min(marcaArriba, zonaAbajo)));
        }

        if (medioArriba - medioAbajo >= minimo)
        {
            if (zonaIzquierda - marcaIzquierda >= minimo)
            {
                restos.Add((marcaIzquierda, medioAbajo, Math.Min(marcaDerecha, zonaIzquierda), medioArriba));
            }

            if (marcaDerecha - zonaDerecha >= minimo)
            {
                restos.Add((Math.Max(marcaIzquierda, zonaDerecha), medioAbajo, marcaDerecha, medioArriba));
            }
        }

        return restos;
    }

    /// <summary>
    /// Busca el objeto de contenido que hay en un punto y devuelve sus límites en puntos del
    /// PDF (origen abajo a la izquierda), o <c>null</c> si no hay nada ahí.
    /// </summary>
    public static int FindObjectAt(
        byte[] source,
        int pageIndex,
        double x,
        double y,
        out (double Left, double Bottom, double Right, double Top) bounds,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        bounds = default;

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return -1;
        }

        using var page = document.LoadPage(pageIndex);

        var height = page.Height;
        var pdfY = height - y;
        var total = PdfPageContent.CountObjects(page);

        // De arriba abajo: el último objeto dibujado es el que se ve encima.
        for (var index = total - 1; index >= 0; index--)
        {
            if (PdfPageContent.GetObjectBounds(page, index) is not { } limites)
            {
                continue;
            }

            if (x >= limites.Left && x <= limites.Right && pdfY >= limites.Bottom && pdfY <= limites.Top)
            {
                bounds = limites;
                return index;
            }
        }

        return -1;
    }

    /// <summary>Desplaza un objeto de contenido concreto y devuelve el PDF resultante.</summary>
    public static byte[] MoveObject(
        byte[] source,
        int pageIndex,
        int objectIndex,
        double offsetX,
        double offsetY,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La página indicada no existe.");
        }

        using var page = document.LoadPage(pageIndex);

        if (objectIndex < 0 || objectIndex >= PdfPageContent.CountObjects(page))
        {
            throw new ArgumentOutOfRangeException(nameof(objectIndex), "El objeto indicado no existe.");
        }

        // El desplazamiento llega en coordenadas de pantalla (y hacia abajo).
        _ = PdfPageContent.MoveObject(page, objectIndex, offsetX, -offsetY);
        return document.SaveBytes();
    }

    /// <summary>Qué hay en un punto de la página.</summary>
    public enum HitKind
    {
        /// <summary>Nada.</summary>
        None,

        /// <summary>Un objeto del contenido (imagen, texto, forma).</summary>
        Content,

        /// <summary>Una anotación (firma, nota, resaltado de otro programa…).</summary>
        Annotation,
    }

    /// <summary>Objeto encontrado en un punto, con lo que hace falta para moverlo o quitarlo.</summary>
    public readonly record struct PageHit(
        HitKind Kind,
        int Index,
        double Left,
        double Bottom,
        double Right,
        double Top);

    /// <summary>
    /// Busca lo que hay en un punto (puntos del PDF, desde arriba). Se mira primero las
    /// anotaciones, que se dibujan encima del contenido.
    /// </summary>
    public static PageHit FindHit(byte[] source, int pageIndex, double x, double y, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return default;
        }

        using var page = document.LoadPage(pageIndex);

        var pdfY = page.Height - y;
        var anotaciones = page.ReadAnnotations();
        var totalAnotaciones = page.AnnotationCount;

        for (var index = Math.Min(anotaciones.Count, totalAnotaciones) - 1; index >= 0; index--)
        {
            var anotacion = anotaciones[index];

            if (x >= anotacion.Left && x <= anotacion.Right && pdfY >= anotacion.Bottom && pdfY <= anotacion.Top)
            {
                return new PageHit(HitKind.Annotation, index, anotacion.Left, anotacion.Bottom, anotacion.Right, anotacion.Top);
            }
        }

        // El contenido se busca en la misma página ya abierta: no hace falta recargar nada.
        for (var index = PdfPageContent.CountObjects(page) - 1; index >= 0; index--)
        {
            if (PdfPageContent.GetObjectBounds(page, index) is not { } limites)
            {
                continue;
            }

            if (x >= limites.Left && x <= limites.Right && pdfY >= limites.Bottom && pdfY <= limites.Top)
            {
                return new PageHit(HitKind.Content, index, limites.Left, limites.Bottom, limites.Right, limites.Top);
            }
        }

        return default;
    }

    /// <summary>Mueve lo que hay en un punto (contenido o anotación) y devuelve el PDF.</summary>
    public static byte[] MoveHit(
        byte[] source,
        int pageIndex,
        double x,
        double y,
        double offsetX,
        double offsetY,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var encontrado = FindHit(source, pageIndex, x, y, password);
        if (encontrado.Kind == HitKind.None)
        {
            return source;
        }

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return source;
        }

        using var page = document.LoadPage(pageIndex);

        if (encontrado.Kind == HitKind.Annotation)
        {
            // La Y de la pantalla va hacia abajo; la del PDF, hacia arriba.
            _ = page.MoveAnnotation(encontrado.Index, offsetX, -offsetY);
            return document.SaveBytes();
        }

        _ = PdfPageContent.MoveObject(page, encontrado.Index, offsetX, -offsetY);
        return document.SaveBytes();
    }

    /// <summary>Quita lo que hay en un punto, sea contenido o anotación.</summary>
    public static byte[] RemoveHit(byte[] source, int pageIndex, double x, double y, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var encontrado = FindHit(source, pageIndex, x, y, password);
        if (encontrado.Kind == HitKind.None)
        {
            return source;
        }

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return source;
        }

        using var page = document.LoadPage(pageIndex);

        if (encontrado.Kind == HitKind.Annotation)
        {
            _ = page.RemoveAnnotation(encontrado.Index);
        }
        else
        {
            _ = PdfPageContent.RemoveObject(page, encontrado.Index);
        }

        return document.SaveBytes();
    }

    /// <summary>
    /// Borra todo lo que hay dentro de una zona: los objetos del contenido y las anotaciones.
    /// Las coordenadas vienen de la pantalla, con el cero arriba.
    /// </summary>
    /// <returns>Cuántas cosas se quitaron.</returns>
    public static (byte[] Pdf, int Quitados) RemoveArea(
        byte[] source,
        int pageIndex,
        double left,
        double top,
        double right,
        double bottom,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return (source, 0);
        }

        using var page = document.LoadPage(pageIndex);

        var alto = page.Height;
        var pdfLeft = Math.Min(left, right);
        var pdfRight = Math.Max(left, right);
        var pdfBottom = alto - Math.Max(top, bottom);
        var pdfTop = alto - Math.Min(top, bottom);

        var quitados = PdfPageContent.RemoveObjectsInArea(page, pdfLeft, pdfBottom, pdfRight, pdfTop);

        var anotaciones = page.ReadAnnotations();
        for (var index = Math.Min(anotaciones.Count, page.AnnotationCount) - 1; index >= 0; index--)
        {
            var anotacion = anotaciones[index];
            if (anotacion.Right < pdfLeft
                || anotacion.Left > pdfRight
                || anotacion.Top < pdfBottom
                || anotacion.Bottom > pdfTop)
            {
                continue;
            }

            if (page.RemoveAnnotation(index))
            {
                quitados++;
            }
        }

        return quitados == 0 ? (source, 0) : (document.SaveBytes(), quitados);
    }

    /// <summary>
    /// Mueve todos los objetos de contenido y las anotaciones que estén dentro de la zona
    /// marcada. Sirve para recolocar un bloque entero (un recorte, una firma con su texto,
    /// una tabla) sin tocar lo de fuera. Las coordenadas de la zona van en puntos PDF con
    /// el cero arriba a la izquierda, como se ven en pantalla.
    /// </summary>
    /// <returns>Cuántos objetos y anotaciones se movieron.</returns>
    public static (byte[] Pdf, int Movidos) MoveArea(
        byte[] source,
        int pageIndex,
        double left,
        double top,
        double right,
        double bottom,
        double offsetX,
        double offsetY,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return (source, 0);
        }

        if (Math.Abs(offsetX) < 0.01 && Math.Abs(offsetY) < 0.01)
        {
            return (source, 0);
        }

        using var page = document.LoadPage(pageIndex);

        var alto = page.Height;

        // La pantalla cuenta desde arriba; el PDF, desde abajo.
        var pdfLeft = Math.Min(left, right);
        var pdfRight = Math.Max(left, right);
        var pdfBottom = alto - Math.Max(top, bottom);
        var pdfTop = alto - Math.Min(top, bottom);

        var movidos = PdfPageContent.TransformObjectsInArea(
            page,
            pdfLeft,
            pdfBottom,
            pdfRight,
            pdfTop,
            offsetX,
            -offsetY);

        var anotaciones = page.ReadAnnotations();
        for (var index = Math.Min(anotaciones.Count, page.AnnotationCount) - 1; index >= 0; index--)
        {
            var anotacion = anotaciones[index];

            // Solo las que caben dentro de la zona.
            if (anotacion.Left < pdfLeft
                || anotacion.Right > pdfRight
                || anotacion.Bottom < pdfBottom
                || anotacion.Top > pdfTop)
            {
                continue;
            }

            if (page.MoveAnnotation(index, offsetX, -offsetY))
            {
                movidos++;
            }
        }

        return movidos == 0 ? (source, 0) : (document.SaveBytes(), movidos);
    }

    /// <summary>Una nota del documento: en qué página está, su índice y su hueco.</summary>
    public readonly record struct NoteInfo(
        int PageIndex,
        int Index,
        double Left,
        double Bottom,
        double Right,
        double Top,
        string Text);

    /// <summary>Todas las notas (anotaciones de tipo <c>Text</c>) del documento.</summary>
    public static IReadOnlyList<NoteInfo> ListNotes(byte[] source, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var notas = new List<NoteInfo>();

        using var document = PdfiumDocument.Load(source, password);

        for (var pagina = 0; pagina < document.PageCount; pagina++)
        {
            using var hoja = document.LoadPage(pagina);
            var anotaciones = hoja.ReadAnnotations();
            var total = Math.Min(anotaciones.Count, hoja.AnnotationCount);

            for (var index = 0; index < total; index++)
            {
                var anotacion = anotaciones[index];

                if (!string.Equals(anotacion.Subtype, "Text", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                notas.Add(new NoteInfo(
                    pagina,
                    index,
                    anotacion.Left,
                    anotacion.Bottom,
                    anotacion.Right,
                    anotacion.Top,
                    anotacion.Contents ?? string.Empty));
            }
        }

        return notas;
    }

    /// <summary>
    /// Dibuja una flecha como contenido de la página (cuerpo y punta). Las anotaciones de tipo
    /// <c>Line</c> no llevan apariencia y no se verían: por eso la flecha se pinta dentro.
    /// Las coordenadas van en puntos PDF, con el cero abajo a la izquierda.
    /// </summary>
    public static byte[] Arrow(
        byte[] source,
        int pageIndex,
        double startX,
        double startY,
        double endX,
        double endY,
        byte red,
        byte green,
        byte blue,
        double strokeWidth = 2,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return source;
        }

        using var page = document.LoadPage(pageIndex);

        if (!PdfPageContent.StrokeLine(page, startX, startY, endX, endY, red, green, blue, strokeWidth))
        {
            return source;
        }

        var dx = endX - startX;
        var dy = endY - startY;
        var largo = Math.Sqrt((dx * dx) + (dy * dy));

        if (largo > 1)
        {
            var ux = dx / largo;
            var uy = dy / largo;
            var cabeza = Math.Min(26, Math.Max(9, largo * 0.28));
            const double angulo = 0.45;

            var cos = Math.Cos(angulo);
            var sin = Math.Sin(angulo);

            var ax = endX - (((ux * cos) - (uy * sin)) * cabeza);
            var ay = endY - (((uy * cos) + (ux * sin)) * cabeza);
            var bx = endX - (((ux * cos) + (uy * sin)) * cabeza);
            var by = endY - (((uy * cos) - (ux * sin)) * cabeza);

            _ = PdfPageContent.StrokeLine(page, endX, endY, ax, ay, red, green, blue, strokeWidth);
            _ = PdfPageContent.StrokeLine(page, endX, endY, bx, by, red, green, blue, strokeWidth);
        }

        return document.SaveBytes();
    }

    /// <summary>Quita el objeto de contenido indicado y devuelve el PDF resultante.</summary>
    public static byte[] RemoveObject(byte[] source, int pageIndex, int objectIndex, string? password = null)    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La página indicada no existe.");
        }

        using var page = document.LoadPage(pageIndex);

        if (objectIndex < 0 || objectIndex >= PdfPageContent.CountObjects(page))
        {
            throw new ArgumentOutOfRangeException(nameof(objectIndex), "El objeto indicado no existe.");
        }

        _ = PdfPageContent.RemoveObject(page, objectIndex);
        return document.SaveBytes();
    }

    /// <summary>
    /// Borra el contenido que haya en la franja donde se escribió una numeración anterior.
    /// Sirve para cambiarla sin que queden dos números encima.
    /// </summary>
    /// <returns>Cuántos objetos se quitaron.</returns>
    public static byte[] RemovePageNumberArea(
        byte[] source,
        PageNumberOptions options,
        out int removed,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        using var document = PdfiumDocument.Load(source, password);
        removed = 0;

        var altoFranja = Math.Max(18, options.FontSize * 2.4);

        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);
            var width = page.Width;
            var height = page.Height;

            var esCabecera = options.Position is PageNumberPosition.TopCenter
                or PageNumberPosition.TopRight
                or PageNumberPosition.TopLeft;

            var abajo = esCabecera ? height - altoFranja : 0;
            var arriba = esCabecera ? height : altoFranja;

            removed += PdfPageContent.RemoveObjectsInArea(page, 0, abajo, width, arriba);
        }

        return removed > 0 ? document.SaveBytes() : source;
    }

    /// <summary>
    /// Mueve la imagen que hay en el punto indicado. Devuelve el PDF nuevo y el índice del objeto
    /// movido, o <c>-1</c> si ahí no había ninguna imagen.
    /// </summary>
    /// <param name="x">Coordenada desde el borde izquierdo, en puntos.</param>
    /// <param name="y">Coordenada desde el borde superior, en puntos.</param>
    public static int MoveImage(
        byte[] source,
        int pageIndex,
        double x,
        double y,
        double offsetX,
        double offsetY,
        out byte[] result,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La página indicada no existe.");
        }

        using var page = document.LoadPage(pageIndex);

        var indice = PdfPageContent.FindImageAt(page, x, page.Height - y);
        if (indice < 0)
        {
            result = source;
            return -1;
        }

        // En la pantalla se baja con +y; en el PDF, se baja con -y.
        _ = PdfPageContent.MoveObject(page, indice, offsetX, -offsetY);
        result = document.SaveBytes();
        return indice;
    }

    /// <summary>
    /// Elimina de verdad el contenido que cae dentro de las zonas indicadas y tapa el hueco con
    /// una anotación opaca. El texto redactado deja de estar en el archivo: se puede comprobar
    /// volviendo a extraerlo.
    /// </summary>
    /// <returns>Cuántos objetos de contenido se eliminaron.</returns>
    public static int Redact(
        byte[] source,
        IReadOnlyList<RedactionArea> areas,
        out byte[] result,
        string? password = null,
        bool paintBlack = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(areas);

        using var document = PdfiumDocument.Load(source, password);

        var removed = 0;
        var filled = 0;

        foreach (var group in areas.GroupBy(area => area.PageIndex))
        {
            if (group.Key < 0 || group.Key >= document.PageCount)
            {
                continue;
            }

            using var page = document.LoadPage(group.Key);

            foreach (var area in group)
            {
                var left = Math.Min(area.Left, area.Right);
                var right = Math.Max(area.Left, area.Right);
                var bottom = Math.Min(area.Bottom, area.Top);
                var top = Math.Max(area.Bottom, area.Top);

                if (right - left < 1 || top - bottom < 1)
                {
                    continue;
                }

                removed += PdfPageContent.RemoveObjectsInArea(page, left, bottom, right, top);

                if (paintBlack && page.AddAnnotation(new PdfAnnotSpec(
                    "Square", left, bottom, right, top, 0, 0, 0, 255, Filled: true)))
                {
                    filled++;
                }
            }
        }

        _ = filled;
        result = document.SaveBytes();
        return removed;
    }

    /// <summary>
    /// Fija las anotaciones y los formularios dentro de la página: dejan de poder editarse y se
    /// ven igual en cualquier lector.
    /// </summary>
    /// <returns>Cuántas páginas se aplanaron correctamente.</returns>
    public static int FlattenForm(byte[] source, out byte[] result, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        using var document = PdfiumDocument.Load(source, password);

        var flattened = 0;
        for (var index = 0; index < document.PageCount; index++)
        {
            using var page = document.LoadPage(index);
            if (PdfPageContent.FlattenAnnotations(page))
            {
                flattened++;
            }
        }

        result = document.SaveBytes();
        return flattened;
    }

    private static (double X, double Y) PositionInPage(PdfiumPage page, PageNumberOptions options)
    {
        var margin = options.Margin;
        var halfText = options.FontSize * 0.5 * options.Format.Length / 2;

        return options.Position switch
        {
            PageNumberPosition.BottomRight => (page.Width - margin - halfText, margin),
            PageNumberPosition.BottomLeft => (margin + halfText, margin),
            PageNumberPosition.TopCenter => (page.Width / 2, page.Height - margin),
            PageNumberPosition.TopRight => (page.Width - margin - halfText, page.Height - margin),
            PageNumberPosition.TopLeft => (margin + halfText, page.Height - margin),
            _ => (page.Width / 2, margin),
        };
    }
}
