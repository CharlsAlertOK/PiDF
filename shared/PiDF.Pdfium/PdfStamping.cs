using System.Globalization;

namespace PiDF.Pdfium;

/// <summary>DÃ³nde se escribe el nÃºmero dentro de la pÃ¡gina.</summary>
public enum PageNumberPosition
{
    BottomCenter,
    BottomRight,
    BottomLeft,
    TopCenter,
    TopRight,
    TopLeft,
}

/// <summary>CÃ³mo se dibuja una marca de agua de texto.</summary>
public sealed record WatermarkOptions
{
    /// <summary>Texto que se repite en el centro de la pÃ¡gina.</summary>
    public string Text { get; init; } = "BORRADOR";

    public double FontSize { get; init; } = 72;

    /// <summary>Opacidad entre 0 y 1. Con 0,18 el texto se lee sin tapar el contenido.</summary>
    public double Opacity { get; init; } = 0.18;

    public double RotationDegrees { get; init; } = 45;

    public byte Red { get; init; } = 110;

    public byte Green { get; init; } = 110;

    public byte Blue { get; init; } = 110;

    /// <summary>PÃ¡ginas donde se aplica (0-based). VacÃ­o o nulo significa todas.</summary>
    public IReadOnlyCollection<int>? Pages { get; init; }
}

/// <summary>CÃ³mo se numeran las pÃ¡ginas. <c>{n}</c> es el nÃºmero y <c>{total}</c> el total.</summary>
public sealed record PageNumberOptions
{
    public string Format { get; init; } = "{n} / {total}";

    public double FontSize { get; init; } = 10;

    /// <summary>SeparaciÃ³n desde el borde, en puntos.</summary>
    public double Margin { get; init; } = 28;

    public PageNumberPosition Position { get; init; } = PageNumberPosition.BottomCenter;

    public byte Red { get; init; } = 70;

    public byte Green { get; init; } = 70;

    public byte Blue { get; init; } = 70;

    /// <summary>Primer nÃºmero que se escribe. Sirve para continuar una numeraciÃ³n.</summary>
    public int StartAt { get; init; } = 1;
}

/// <summary>Zona de una pÃ¡gina cuyo contenido se elimina al redactar.</summary>
/// <param name="PageIndex">PÃ¡gina afectada (0-based).</param>
public readonly record struct RedactionArea(
    int PageIndex,
    double Left,
    double Bottom,
    double Right,
    double Top);

/// <summary>Recuadro marcado sobre la pÃ¡gina, con el origen arriba a la izquierda.</summary>
public readonly record struct EditArea(int PageIndex, double Left, double Top, double Right, double Bottom);

/// <summary>
/// Escribe marcas de agua, numeraciÃ³n y redacciÃ³n sobre un documento existente. Los cambios se
/// hacen sobre una copia: el archivo de origen nunca queda a medias.
/// </summary>
/// <remarks>
/// El contenido nuevo es texto real dentro de la pÃ¡gina, asÃ­ que lo ven todos los lectores y
/// se puede buscar. Las imÃ¡genes y las formas no se pueden aÃ±adir todavÃ­a porque PDFium solo
/// escribe objetos de texto al regenerar el contenido (comprobado con la versiÃ³n 160); para
/// tapar una zona redactada se usa una anotaciÃ³n rellena, que sÃ­ se guarda.
/// </remarks>
public static class PdfStamping
{
    /// <summary>Pone una marca de agua de texto en las pÃ¡ginas indicadas.</summary>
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

            // El texto se encoge para que quepa en el ancho Ãºtil de la pÃ¡gina.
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

    /// <summary>Escribe el nÃºmero de pÃ¡gina en el pie (o donde se indique).</summary>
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
    /// Escribe texto nuevo dentro de un recuadro de la pÃ¡gina, sin tocar el que ya habÃ­a. Si el
    /// recuadro estÃ¡ encima de un texto viejo, primero se tapa con <see cref="Cover"/>: asÃ­ se
    /// Â«corrigeÂ» un documento sin reescribir su contenido original.
    /// </summary>
    /// <param name="lines">Una entrada por lÃ­nea; las vacÃ­as se saltan.</param>
    /// <returns>El PDF con el texto aÃ±adido.</returns>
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
            throw new ArgumentOutOfRangeException(nameof(area), "La pÃ¡gina indicada no existe.");
        }

        using var page = document.LoadPage(area.PageIndex);

        var alto = page.Height;
        var izquierda = Math.Min(area.Left, area.Right);
        var derecha = Math.Max(area.Left, area.Right);
        var arriba = Math.Min(area.Top, area.Bottom);
        var centroX = (izquierda + derecha) / 2;

        // Cada lÃ­nea baja un renglÃ³n; la primera queda pegada al borde de arriba.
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
            throw new ArgumentOutOfRangeException(nameof(area), "La pÃ¡gina indicada no existe.");
        }

        using var page = document.LoadPage(area.PageIndex);

        var zona = ZonaEnPdf(page, area.Left, area.Top, area.Right, area.Bottom);

        _ = PdfPageContent.FillRectangle(
            page,
            zona.Left,
            zona.Bottom,
            zona.Right,
            zona.Top,
            red,
            green,
            blue);

        return document.SaveBytes();
    }

    /// <summary>
    /// Pasa una zona de la pÃ¡gina tal y como se ve (origen arriba a la izquierda) a coordenadas
    /// PDF (origen abajo a la izquierda). Se usa la misma matriz que la extracciÃ³n de texto:
    /// restar la altura se desvÃ­a cuando la caja de recorte no empieza en cero.
    /// </summary>
    private static (double Left, double Bottom, double Right, double Top) ZonaEnPdf(
        PdfiumPage page,
        double left,
        double top,
        double right,
        double bottom)
    {
        var (x1, y1) = page.ViewToPdf(Math.Min(left, right), Math.Min(top, bottom));
        var (x2, y2) = page.ViewToPdf(Math.Max(left, right), Math.Max(top, bottom));

        return (Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
    }

    /// <summary>QuÃ© se pinta sobre la zona marcada.</summary>
    public enum PageMark
    {
        /// <summary>Relleno translÃºcido que deja leer el texto.</summary>
        Highlight,

        /// <summary>LÃ­nea por debajo del texto.</summary>
        Underline,

        /// <summary>LÃ­nea que tacha el texto.</summary>
        StrikeOut,

        /// <summary>Borde de un rectÃ¡ngulo, con el color y el grosor indicados.</summary>
        Box,
    }

    /// <summary>
    /// Pinta una marca dentro del contenido de la pÃ¡gina: se ve en cualquier lector y no
    /// depende de que el motor genere la apariencia de una anotaciÃ³n.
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

        using (var document = PdfiumDocument.Load(source, password))
        {
            if (area.PageIndex < 0 || area.PageIndex >= document.PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(area), "La pÃ¡gina indicada no existe.");
            }
        }

        var (pdf, pintadas) = MarcarZonas(
            source,
            area.PageIndex,
            [(area.Left, area.Top, area.Right, area.Bottom)],
            mark,
            red,
            green,
            blue,
            strokeWidth,
            password);

        if (pintadas == 0)
        {
            throw new InvalidOperationException("No se pudo pintar la marca en la pÃ¡gina.");
        }

        return pdf;
    }

    /// <summary>
    /// Pinta la misma marca en varias zonas de una pÃ¡gina de golpe. Es lo que necesita
    /// resaltar un texto seleccionado, que ocupa varias lÃ­neas y hay que abrir el PDF una vez.
    /// </summary>
    /// <returns>El PDF con las marcas, o el mismo si ninguna zona era vÃ¡lida.</returns>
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

        return MarcarZonas(source, pageIndex, areas, mark, red, green, blue, strokeWidth, password).Pdf;
    }

    /// <summary>
    /// Pinta todas las zonas de una vez. Primero quita las marcas anteriores del mismo color
    /// que toquen alguna zona y aparta los trozos que quedan fuera; despuÃ©s calcula los trozos
    /// nuevos que no pisan nada; y al final inserta todo y rehace el contenido de la pÃ¡gina
    /// una sola vez.
    /// </summary>
    /// <remarks>
    /// Rehacer el contenido es lo caro de una pÃ¡gina grande: antes se hacÃ­a una vez por objeto
    /// (decenas en un pÃ¡rrafo), y por eso resaltar tardaba y podÃ­a tumbar el programa.
    /// </remarks>
    private static (byte[] Pdf, int Pintadas) MarcarZonas(
        byte[] source,
        int pageIndex,
        IReadOnlyList<(double Left, double Top, double Right, double Bottom)> areas,
        PageMark mark,
        byte red,
        byte green,
        byte blue,
        double strokeWidth,
        string? password)
    {
        using var document = PdfiumDocument.Load(source, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return (source, 0);
        }

        using var page = document.LoadPage(pageIndex);

        var nuevas = new List<(double Left, double Bottom, double Right, double Top)>(areas.Count);

        foreach (var area in areas)
        {
            // De Â«lo que se veÂ» a coordenadas PDF con la misma matriz que usa la extracciÃ³n de
            // texto: asÃ­ la marca cae justo sobre el texto aunque la pÃ¡gina estÃ© girada o su
            // caja de recorte no empiece en cero.
            var (x1, y1) = page.ViewToPdf(area.Left, area.Top);
            var (x2, y2) = page.ViewToPdf(area.Right, area.Bottom);

            var izquierda = Math.Min(x1, x2);
            var derecha = Math.Max(x1, x2);
            var arriba = Math.Min(y1, y2);
            var abajo = Math.Max(y1, y2);

            if (derecha - izquierda < 0.5 || abajo - arriba < 0.5)
            {
                continue;
            }

            nuevas.Add((izquierda, arriba, derecha, abajo));
        }

        if (nuevas.Count == 0)
        {
            return (source, 0);
        }

        // Un borde sÃ­ puede solaparse: no es una capa de color y cortarlo se verÃ­a peor.
        if (mark == PageMark.Box)
        {
            var bordes = 0;
            foreach (var zona in nuevas)
            {
                if (PintarMarca(page, zona.Left, zona.Bottom, zona.Right, zona.Top, mark, red, green, blue, strokeWidth, generateContent: false))
                {
                    bordes++;
                }
            }

            if (bordes == 0)
            {
                return (source, 0);
            }

            _ = PdfPageContent.SaveContent(page);
            return (document.SaveBytes(), bordes);
        }

        var esLinea = mark is PageMark.Underline or PageMark.StrikeOut;

        // Solo se recortan marcas con el tamaÃ±o de un renglÃ³n: si una pÃ¡gina tiene un fondo o
        // una franja del mismo color, no se toca.
        var altoMaximo = (nuevas.Max(zona => zona.Top - zona.Bottom) * 2.5) + 12;

        // 1. Marcas anteriores del mismo color que tocan alguna zona, sin repetir ninguna.
        var anteriores = new List<(int Indice, double Left, double Bottom, double Right, double Top)>();

        foreach (var zona in nuevas)
        {
            foreach (var marca in PdfPageContent.FindMarksInArea(
                page, zona.Left, zona.Bottom, zona.Right, zona.Top, red, green, blue, minimo: 0))
            {
                if (marca.Top - marca.Bottom > altoMaximo)
                {
                    continue;
                }

                if (!anteriores.Exists(otra => otra.Indice == marca.Index))
                {
                    anteriores.Add((marca.Index, marca.Left, marca.Bottom, marca.Right, marca.Top));
                }
            }
        }

        var piezas = new List<(double Left, double Bottom, double Right, double Top)>();

        // 2. De cada marca anterior se aparta lo que queda fuera de las zonas nuevas que de
        //    verdad la pisan. Importante: de una raya solo se descuenta lo de su misma lÃ­nea.
        foreach (var anterior in anteriores.OrderByDescending(marca => marca.Indice))
        {
            var pisadas = nuevas
                .Where(zona => Solapan(
                    (anterior.Left, anterior.Bottom, anterior.Right, anterior.Top),
                    zona,
                    esLinea))
                .ToList();

            var restos = RestarTodas(
                (anterior.Left, anterior.Bottom, anterior.Right, anterior.Top),
                pisadas,
                esLinea);

            if (PdfPageContent.RemoveObjectQuietly(page, anterior.Indice))
            {
                piezas.AddRange(restos);
            }
        }

        // 3. Las zonas nuevas, cada trozo una sola vez (tampoco entre ellas).
        var puestas = new List<(double Left, double Bottom, double Right, double Top)>(nuevas.Count);

        foreach (var zona in nuevas)
        {
            var pisadas = puestas.Where(otra => Solapan(zona, otra, esLinea)).ToList();
            piezas.AddRange(RestarTodas(zona, pisadas, esLinea));
            puestas.Add(zona);
        }

        // 4. Se inserta todo y se rehace el contenido una Ãºnica vez.
        var pintadas = 0;

        foreach (var pieza in piezas)
        {
            if (PintarMarca(page, pieza.Left, pieza.Bottom, pieza.Right, pieza.Top, mark, red, green, blue, strokeWidth, generateContent: false))
            {
                pintadas++;
            }
        }

        if (pintadas == 0)
        {
            return (source, 0);
        }

        _ = PdfPageContent.SaveContent(page);
        return (document.SaveBytes(), pintadas);
    }

    /// <summary>
    /// Si dos cajas se pisan de verdad. Una raya (subrayado o tachado) solo se pisa con otra
    /// de su misma lÃ­nea: dos rayas a distinta altura nunca se estorban aunque coincidan en
    /// horizontal.
    /// </summary>
    private static bool Solapan(
        (double Left, double Bottom, double Right, double Top) a,
        (double Left, double Bottom, double Right, double Top) b,
        bool esLinea)
    {
        var izquierda = Math.Max(a.Left, b.Left);
        var derecha = Math.Min(a.Right, b.Right);

        if (derecha - izquierda <= 0.01)
        {
            return false;
        }

        if (esLinea)
        {
            // Una raya se pinta en el borde de abajo del renglÃ³n (subrayado) o en su mitad
            // (tachado). Se considera de la misma lÃ­nea si cae dentro del alto de la otra caja.
            var centro = (a.Bottom + a.Top) / 2;
            return centro >= b.Bottom - 2 && centro <= b.Top + 2;
        }

        var abajo = Math.Max(a.Bottom, b.Bottom);
        var arriba = Math.Min(a.Top, b.Top);
        return arriba - abajo > 0.01;
    }

    /// <summary>Los trozos de una caja que quedan fuera de todas las demÃ¡s.</summary>
    private static List<(double Left, double Bottom, double Right, double Top)> RestarTodas(
        (double Left, double Bottom, double Right, double Top) caja,
        IReadOnlyList<(double Left, double Bottom, double Right, double Top)> fuera,
        bool esLinea)
    {
        var trozos = new List<(double Left, double Bottom, double Right, double Top)> { caja };

        foreach (var otra in fuera)
        {
            var siguientes = new List<(double Left, double Bottom, double Right, double Top)>(trozos.Count + 2);

            foreach (var trozo in trozos)
            {
                siguientes.AddRange(RestosDeCaja(
                    trozo.Left, trozo.Bottom, trozo.Right, trozo.Top,
                    otra.Left, otra.Bottom, otra.Right, otra.Top,
                    esLinea));
            }

            trozos = siguientes;

            if (trozos.Count == 0)
            {
                break;
            }
        }

        return trozos;
    }

    /// <summary>
    /// Pinta una marca en una caja de la pÃ¡gina, en coordenadas PDF (cero abajo).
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
        double strokeWidth,
        bool generateContent = true)
        => mark switch
        {
            PageMark.Highlight => PdfPageContent.HighlightArea(
                page, izquierda, abajo, derecha, arriba, red, green, blue, generateContent: generateContent),
            PageMark.Box => PdfPageContent.StrokeRectangle(
                page, izquierda, abajo, derecha, arriba, red, green, blue, strokeWidth, generateContent),
            PageMark.Underline => PdfPageContent.StrokeLine(
                page, izquierda, abajo, derecha, abajo, red, green, blue, strokeWidth, generateContent),
            _ => PdfPageContent.StrokeLine(
                page,
                izquierda,
                (abajo + arriba) / 2,
                derecha,
                (abajo + arriba) / 2,
                red,
                green,
                blue,
                strokeWidth,
                generateContent),
        };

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

        // En una raya se exige un trozo mayor: los bordes que PDFium cuenta de mÃ¡s por el
        // grosor del trazo (1-2 pt) no son una raya que haya que repintar.
        const double minimoRaya = 3;

        var restos = new List<(double Left, double Bottom, double Right, double Top)>(4);

        // Una raya se recorta solo por los lados: los trozos siguen siendo rayas.
        if (esLinea)
        {
            if (zonaIzquierda - marcaIzquierda >= minimoRaya)
            {
                restos.Add((
                    marcaIzquierda,
                    marcaAbajo,
                    Math.Min(marcaDerecha, zonaIzquierda),
                    marcaArriba));
            }

            if (marcaDerecha - zonaDerecha >= minimoRaya)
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
    /// Busca el objeto de contenido que hay en un punto y devuelve sus lÃ­mites en puntos del
    /// PDF (origen abajo a la izquierda), o <c>null</c> si no hay nada ahÃ­.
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

        var (pdfX, pdfY) = page.ViewToPdf(x, y);
        var total = PdfPageContent.CountObjects(page);

        // De arriba abajo: el Ãºltimo objeto dibujado es el que se ve encima.
        for (var index = total - 1; index >= 0; index--)
        {
            if (PdfPageContent.GetObjectBounds(page, index) is not { } limites)
            {
                continue;
            }

            if (pdfX >= limites.Left && pdfX <= limites.Right && pdfY >= limites.Bottom && pdfY <= limites.Top)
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
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La pÃ¡gina indicada no existe.");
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

    /// <summary>QuÃ© hay en un punto de la pÃ¡gina.</summary>
    public enum HitKind
    {
        /// <summary>Nada.</summary>
        None,

        /// <summary>Un objeto del contenido (imagen, texto, forma).</summary>
        Content,

        /// <summary>Una anotaciÃ³n (firma, nota, resaltado de otro programaâ€¦).</summary>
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

        var (pdfX, pdfY) = page.ViewToPdf(x, y);
        var anotaciones = page.ReadAnnotations();
        var totalAnotaciones = page.AnnotationCount;

        for (var index = Math.Min(anotaciones.Count, totalAnotaciones) - 1; index >= 0; index--)
        {
            var anotacion = anotaciones[index];

            if (pdfX >= anotacion.Left && pdfX <= anotacion.Right && pdfY >= anotacion.Bottom && pdfY <= anotacion.Top)
            {
                return new PageHit(HitKind.Annotation, index, anotacion.Left, anotacion.Bottom, anotacion.Right, anotacion.Top);
            }
        }

        // El contenido se busca en la misma pÃ¡gina ya abierta: no hace falta recargar nada.
        for (var index = PdfPageContent.CountObjects(page) - 1; index >= 0; index--)
        {
            if (PdfPageContent.GetObjectBounds(page, index) is not { } limites)
            {
                continue;
            }

            if (pdfX >= limites.Left && pdfX <= limites.Right && pdfY >= limites.Bottom && pdfY <= limites.Top)
            {
                return new PageHit(HitKind.Content, index, limites.Left, limites.Bottom, limites.Right, limites.Top);
            }
        }

        return default;
    }

    /// <summary>Mueve lo que hay en un punto (contenido o anotaciÃ³n) y devuelve el PDF.</summary>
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

    /// <summary>Quita lo que hay en un punto, sea contenido o anotaciÃ³n.</summary>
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
    /// <returns>CuÃ¡ntas cosas se quitaron.</returns>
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

        var zona = ZonaEnPdf(page, left, top, right, bottom);
        var pdfLeft = zona.Left;
        var pdfRight = zona.Right;
        var pdfBottom = zona.Bottom;
        var pdfTop = zona.Top;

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
    /// Mueve todos los objetos de contenido y las anotaciones que estÃ©n dentro de la zona
    /// marcada. Sirve para recolocar un bloque entero (un recorte, una firma con su texto,
    /// una tabla) sin tocar lo de fuera. Las coordenadas de la zona van en puntos PDF con
    /// el cero arriba a la izquierda, como se ven en pantalla.
    /// </summary>
    /// <returns>CuÃ¡ntos objetos y anotaciones se movieron.</returns>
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

        var zona = ZonaEnPdf(page, left, top, right, bottom);
        var pdfLeft = zona.Left;
        var pdfRight = zona.Right;
        var pdfBottom = zona.Bottom;
        var pdfTop = zona.Top;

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

    /// <summary>Una nota del documento: en quÃ© pÃ¡gina estÃ¡, su Ã­ndice y su hueco.</summary>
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
    /// Dibuja una flecha como contenido de la pÃ¡gina (cuerpo y punta). Las anotaciones de tipo
    /// <c>Line</c> no llevan apariencia y no se verÃ­an: por eso la flecha se pinta dentro.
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
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La pÃ¡gina indicada no existe.");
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
    /// Borra el contenido que haya en la franja donde se escribiÃ³ una numeraciÃ³n anterior.
    /// Sirve para cambiarla sin que queden dos nÃºmeros encima.
    /// </summary>
    /// <returns>CuÃ¡ntos objetos se quitaron.</returns>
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
    /// Mueve la imagen que hay en el punto indicado. Devuelve el PDF nuevo y el Ã­ndice del objeto
    /// movido, o <c>-1</c> si ahÃ­ no habÃ­a ninguna imagen.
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
            throw new ArgumentOutOfRangeException(nameof(pageIndex), "La pÃ¡gina indicada no existe.");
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
    /// una anotaciÃ³n opaca. El texto redactado deja de estar en el archivo: se puede comprobar
    /// volviendo a extraerlo.
    /// </summary>
    /// <returns>CuÃ¡ntos objetos de contenido se eliminaron.</returns>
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
    /// Fija las anotaciones y los formularios dentro de la pÃ¡gina: dejan de poder editarse y se
    /// ven igual en cualquier lector.
    /// </summary>
    /// <returns>CuÃ¡ntas pÃ¡ginas se aplanaron correctamente.</returns>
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
