using PiDF.Pdfium;

namespace PiDF.Labels;

/// <summary>
/// Localiza etiquetas dentro de un PDF comparando el contenido con la proporción
/// del tamaño de etiqueta buscado.
/// </summary>
/// <remarks>
/// Estrategia, de más a menos específica:
/// <list type="number">
///   <item>La página ya es una etiqueta (mismo tamaño y proporción).</item>
///   <item>La hoja se divide por sus zonas en blanco y cada celda se analiza (varias etiquetas).</item>
///   <item>Todo el contenido de la página forma un bloque con la proporción buscada.</item>
///   <item>El contenido se agrupa en bloques conectados y los que tienen la proporción se aceptan.</item>
/// </list>
/// En los tres últimos pasos se exige además que la página sea una hoja de etiquetas:
/// casi toda su tinta tiene que caer dentro de los recortes (ver
/// <see cref="LabelDetectionOptions.MaximumOutsideInkRatio"/>). Así una columna de
/// texto que por casualidad mide 4×6 no se confunde con una etiqueta.
/// El detector nunca recorta contenido: siempre expande hasta la proporción exacta.
/// </remarks>
public static class LabelDetector
{
    /// <summary>Busca etiquetas en todas las páginas del documento.</summary>
    public static IReadOnlyList<LabelCandidate> DetectDocument(
        PdfiumDocument document,
        LabelDetectionOptions? options = null,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);

        var settings = options ?? new LabelDetectionOptions();
        var results = new List<LabelCandidate>();

        for (var pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.AddRange(DetectPage(document, pageIndex, settings));
            progress?.Report(pageIndex + 1);
        }

        return results;
    }

    /// <summary>Busca etiquetas en una página concreta.</summary>
    public static IReadOnlyList<LabelCandidate> DetectPage(
        PdfiumDocument document,
        int pageIndex,
        LabelDetectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var page = document.LoadPage(pageIndex);
        return Detect(page, pageIndex, options ?? new LabelDetectionOptions());
    }

    /// <summary>Analiza una página ya cargada (útil para pruebas y para el visor).</summary>
    public static IReadOnlyList<LabelCandidate> Detect(PdfiumPage page, int pageIndex, LabelDetectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);

        var pageWidth = page.Width;
        var pageHeight = page.Height;

        if (pageWidth <= 0 || pageHeight <= 0)
        {
            return [];
        }

        var target = options.LabelSize.Aspect;
        if (target <= 0)
        {
            return [];
        }

        var raster = ComputeRaster(pageWidth, pageHeight, options);
        var gray = new byte[raster.Width * raster.Height];
        page.RenderGray(gray, raster.Width, raster.Height, raster.Width);

        var map = InkMap.Build(gray, raster.Width, raster.Height, raster.Width, options.InkThreshold);
        if (map.TotalInk == 0)
        {
            return [];
        }

        var structure = InkMap.Build(gray, raster.Width, raster.Height, raster.Width, options.StructureThreshold);

        var scaleX = raster.Width / pageWidth;
        var scaleY = raster.Height / pageHeight;

        // 1. ¿La página ya es una etiqueta?
        if (SizeMatchesLabel(pageWidth, pageHeight, options)
            && AspectDeviation(pageWidth / pageHeight, target) <= options.AspectTolerance * 1.5)
        {
            var whole = new PdfRect(0, 0, pageWidth, pageHeight);
            return
            [
                new LabelCandidate
                {
                    PageIndex = pageIndex,
                    CropRect = whole,
                    InkRect = whole,
                    Kind = LabelDetectionKind.WholePage,
                    Confidence = 0.97,
                    InkCoverage = (double)map.TotalInk / (raster.Width * raster.Height),
                },
            ];
        }

        var gutter = Math.Max(2, (int)Math.Round(options.GutterInches * options.AnalysisDpi));
        var gridCandidates = DetectGrid(map, pageIndex, options, scaleX, scaleY, gutter);

        // Ninguna hoja real lleva quince etiquetas: cuando la rejilla saca muchísimas
        // celdas es que ha partido una página de texto por sus espacios en blanco.
        if (gridCandidates.Count is >= 2 and <= 8
            && ExplainsPage(structure, gridCandidates, scaleX, scaleY, options))
        {
            return Order(gridCandidates);
        }

        if (TryDetectContent(map, pageIndex, options, scaleX, scaleY, pageWidth, pageHeight, out var content))
        {
            return [content];
        }

        var blocks = DetectBlocks(structure, map, raster, pageIndex, options, scaleX, scaleY);
        if (blocks.Count > 0 && ExplainsPage(structure, blocks, scaleX, scaleY, options))
        {
            return Order(blocks);
        }

        if (gridCandidates.Count == 1
            && ExplainsPage(structure, gridCandidates, scaleX, scaleY, options))
        {
            return gridCandidates;
        }

        if (!options.EnableWindowFallback)
        {
            return [];
        }

        return TryDetectWindow(map, pageIndex, options, scaleX, scaleY, pageWidth, pageHeight, out var window)
            ? [window]
            : [];
    }

    private readonly record struct Raster(int Width, int Height);

    private static Raster ComputeRaster(double pageWidth, double pageHeight, LabelDetectionOptions options)
    {
        var dpi = options.AnalysisDpi <= 0 ? 100 : options.AnalysisDpi;
        var width = (int)Math.Ceiling(pageWidth / 72 * dpi);
        var height = (int)Math.Ceiling(pageHeight / 72 * dpi);

        var pixels = (long)width * height;
        if (pixels > options.MaximumAnalysisPixels && pixels > 0)
        {
            var factor = Math.Sqrt((double)options.MaximumAnalysisPixels / pixels);
            width = Math.Max(32, (int)(width * factor));
            height = Math.Max(32, (int)(height * factor));
        }

        return new Raster(Math.Max(32, width), Math.Max(32, height));
    }

    private static List<LabelCandidate> DetectGrid(
        InkMap map,
        int pageIndex,
        LabelDetectionOptions options,
        double scaleX,
        double scaleY,
        int gutter)
    {
        var rows = InkMap.ContentBands(map.IsRowBlank, map.Height, gutter);
        var columns = InkMap.ContentBands(map.IsColumnBlank, map.Width, gutter);

        if (rows.Count * columns.Count <= 1)
        {
            return [];
        }

        var results = new List<LabelCandidate>();

        foreach (var row in rows)
        {
            foreach (var column in columns)
            {
                if (TryCreateCandidate(
                        map,
                        pageIndex,
                        options,
                        scaleX,
                        scaleY,
                        rectangle: map.BoundingBox(column.Start, row.Start, column.End, row.End),
                        pageWidth: map.Width / scaleX,
                        pageHeight: map.Height / scaleY,
                        kind: LabelDetectionKind.Grid,
                        out var candidate))
                {
                    results.Add(candidate);
                }
            }
        }

        return results;
    }

    private static bool TryDetectContent(
        InkMap map,
        int pageIndex,
        LabelDetectionOptions options,
        double scaleX,
        double scaleY,
        double pageWidth,
        double pageHeight,
        out LabelCandidate candidate)
        => TryCreateCandidate(
            map,
            pageIndex,
            options,
            scaleX,
            scaleY,
            rectangle: map.BoundingBox(0, 0, map.Width, map.Height),
            pageWidth,
            pageHeight,
            kind: LabelDetectionKind.Content,
            out candidate);

    /// <summary>
    /// Agrupa la tinta en bloques conectados y evalúa cada uno. Es lo que permite
    /// encontrar la etiqueta cuando la hoja trae marcas de agua, logotipos o texto suelto.
    /// </summary>
    private static List<LabelCandidate> DetectBlocks(
        InkMap structure,
        InkMap map,
        Raster raster,
        int pageIndex,
        LabelDetectionOptions options,
        double scaleX,
        double scaleY)
    {
        if (!options.EnableBlockDetection)
        {
            return [];
        }

        var results = new List<LabelCandidate>();

        foreach (var block in EnumerateBlocks(structure, options))
        {
            // Un bloque que ocupa casi toda la página ya lo cubre el paso de contenido.
            if (block.Bounds.Area > raster.Width * raster.Height * 0.92)
            {
                continue;
            }

            if (block.InkDensity < options.MinimumBlockDensity)
            {
                continue;
            }

            if (TryCreateCandidate(
                    map,
                    pageIndex,
                    options,
                    scaleX,
                    scaleY,
                    rectangle: block.Bounds,
                    pageWidth: map.Width / scaleX,
                    pageHeight: map.Height / scaleY,
                    kind: LabelDetectionKind.Block,
                    out var candidate))
            {
                results.Add(candidate);
            }
        }

        return Deduplicate(results).ToList();
    }

    /// <summary>
    /// Comprueba que las etiquetas encontradas expliquen la página: una hoja de etiquetas
    /// está casi vacía y toda su tinta cae dentro de los recortes. Si queda mucha tinta
    /// fuera (cabeceras, columnas de texto, pies de página) la hoja es un documento y esos
    /// bloques solo se parecían a una etiqueta por casualidad.
    /// </summary>
    private static bool ExplainsPage(
        InkMap structure,
        List<LabelCandidate> candidates,
        double scaleX,
        double scaleY,
        LabelDetectionOptions options)
        => structure.TotalInk > 0
            && OutsideRatio(
                structure,
                candidates.Select(candidate => candidate.CropRect).ToList(),
                scaleX,
                scaleY) <= options.MaximumOutsideInkRatio;

    /// <summary>
    /// Proporción de la tinta de la página que queda fuera de los recortes indicados.
    /// Sirve para diagnosticar por qué una página no se toma por una hoja de etiquetas.
    /// </summary>
    public static double OutsideInkRatio(
        PdfiumPage page,
        IReadOnlyList<PdfRect> crops,
        LabelDetectionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(crops);

        var settings = options ?? new LabelDetectionOptions();
        if (page.Width <= 0 || page.Height <= 0)
        {
            return 1;
        }

        var raster = ComputeRaster(page.Width, page.Height, settings);
        var gray = new byte[raster.Width * raster.Height];
        page.RenderGray(gray, raster.Width, raster.Height, raster.Width);
        var structure = InkMap.Build(gray, raster.Width, raster.Height, raster.Width, settings.StructureThreshold);

        return OutsideRatio(structure, crops.ToList(), raster.Width / page.Width, raster.Height / page.Height);
    }

    private static double OutsideRatio(InkMap structure, List<PdfRect> crops, double scaleX, double scaleY)
    {
        if (structure.TotalInk == 0)
        {
            return 0;
        }

        var width = structure.Width;
        var height = structure.Height;
        var inside = new bool[width * height];

        foreach (var crop in crops)
        {
            var left = Math.Clamp((int)Math.Floor(crop.X * scaleX), 0, width);
            var top = Math.Clamp((int)Math.Floor(crop.Y * scaleY), 0, height);
            var right = Math.Clamp((int)Math.Ceiling(crop.Right * scaleX), 0, width);
            var bottom = Math.Clamp((int)Math.Ceiling(crop.Bottom * scaleY), 0, height);

            for (var y = top; y < bottom; y++)
            {
                var offset = y * width;
                for (var x = left; x < right; x++)
                {
                    inside[offset + x] = true;
                }
            }
        }

        var outside = 0;
        for (var y = 0; y < height; y++)
        {
            if (structure.RowInk[y] == 0)
            {
                continue;
            }

            var offset = y * width;
            for (var x = 0; x < width; x++)
            {
                if (structure.HasInk(x, y) && !inside[offset + x])
                {
                    outside++;
                }
            }
        }

        return (double)outside / structure.TotalInk;
    }

    /// <summary>Bloque de tinta conectado encontrado en una página.</summary>
    public readonly record struct InkBlock(PdfRect Bounds, double InkDensity, int InkPixels);

    /// <summary>
    /// Devuelve los bloques de contenido de una página sin aplicar filtros. Sirve para
    /// diagnosticar por qué una etiqueta no se detecta.
    /// </summary>
    public static IReadOnlyList<InkBlock> DescribeBlocks(PdfiumPage page, LabelDetectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(options);

        var raster = ComputeRaster(page.Width, page.Height, options);
        var gray = new byte[raster.Width * raster.Height];
        page.RenderGray(gray, raster.Width, raster.Height, raster.Width);
        var map = InkMap.Build(gray, raster.Width, raster.Height, raster.Width, options.StructureThreshold);

        var scaleX = raster.Width / page.Width;
        var scaleY = raster.Height / page.Height;

        return EnumerateBlocks(map, options)
            .Select(block => block with { Bounds = ToPoints(block.Bounds, scaleX, scaleY) })
            .OrderByDescending(block => block.Bounds.Area)
            .ToList();
    }

    private static IEnumerable<InkBlock> EnumerateBlocks(InkMap map, LabelDetectionOptions options)
    {
        var width = map.Width;
        var height = map.Height;
        var radius = Math.Clamp(options.BlockDilationPixels, 1, 32);

        var horizontal = new bool[width * height];
        for (var y = 0; y < height; y++)
        {
            var row = y * width;
            for (var x = 0; x < width; x++)
            {
                if (!map.HasInk(x, y))
                {
                    continue;
                }

                var to = Math.Min(width - 1, x + radius);
                for (var i = Math.Max(0, x - radius); i <= to; i++)
                {
                    horizontal[row + i] = true;
                }
            }
        }

        var dilated = new bool[width * height];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (!horizontal[(y * width) + x])
                {
                    continue;
                }

                var to = Math.Min(height - 1, y + radius);
                for (var i = Math.Max(0, y - radius); i <= to; i++)
                {
                    dilated[(i * width) + x] = true;
                }
            }
        }

        var visited = new bool[width * height];
        var pending = new Stack<int>();

        for (var seed = 0; seed < dilated.Length; seed++)
        {
            if (!dilated[seed] || visited[seed])
            {
                continue;
            }

            pending.Clear();
            pending.Push(seed);
            visited[seed] = true;

            var minX = width;
            var minY = height;
            var maxX = -1;
            var maxY = -1;
            var inkPixels = 0;

            while (pending.Count > 0)
            {
                var index = pending.Pop();
                var x = index % width;
                var y = index / width;

                if (map.HasInk(x, y))
                {
                    inkPixels++;
                    if (x < minX)
                    {
                        minX = x;
                    }

                    if (x > maxX)
                    {
                        maxX = x;
                    }

                    if (y < minY)
                    {
                        minY = y;
                    }

                    if (y > maxY)
                    {
                        maxY = y;
                    }
                }

                if (x > 0 && dilated[index - 1] && !visited[index - 1])
                {
                    visited[index - 1] = true;
                    pending.Push(index - 1);
                }

                if (x + 1 < width && dilated[index + 1] && !visited[index + 1])
                {
                    visited[index + 1] = true;
                    pending.Push(index + 1);
                }

                if (y > 0 && dilated[index - width] && !visited[index - width])
                {
                    visited[index - width] = true;
                    pending.Push(index - width);
                }

                if (y + 1 < height && dilated[index + width] && !visited[index + width])
                {
                    visited[index + width] = true;
                    pending.Push(index + width);
                }
            }

            if (maxX < minX || maxY < minY)
            {
                continue;
            }

            var bounds = new PdfRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
            yield return new InkBlock(bounds, inkPixels / bounds.Area, inkPixels);
        }
    }

    private static bool TryDetectWindow(        InkMap map,
        int pageIndex,
        LabelDetectionOptions options,
        double scaleX,
        double scaleY,
        double pageWidth,
        double pageHeight,
        out LabelCandidate candidate)
    {
        var box = map.BoundingBox(0, 0, map.Width, map.Height);
        if (box is null)
        {
            candidate = null!;
            return false;
        }

        // Último recurso: aceptar solo si el bloque está cerca de la proporción y
        // rodeado de márgenes limpios (si no, sería texto normal, no una etiqueta).
        var ink = ToPoints(box.Value, scaleX, scaleY);
        var deviation = AspectDeviation(ink.Aspect, options.LabelSize.Aspect);
        if (deviation > 0.22 || !SizeMatchesLabel(ink.Width, ink.Height, options, relaxed: true))
        {
            candidate = null!;
            return false;
        }

        if (!TryCreateCandidate(
                map,
                pageIndex,
                options,
                scaleX,
                scaleY,
                box,
                pageWidth,
                pageHeight,
                LabelDetectionKind.Window,
                out candidate))
        {
            return false;
        }

        var ring = map.BorderBlankRatio(
            (int)Math.Round(candidate.CropRect.X * scaleX),
            (int)Math.Round(candidate.CropRect.Y * scaleY),
            (int)Math.Round(candidate.CropRect.Right * scaleX),
            (int)Math.Round(candidate.CropRect.Bottom * scaleY),
            ring: 2);

        if (ring < 0.85)
        {
            candidate = null!;
            return false;
        }

        candidate = candidate with { Confidence = Math.Min(candidate.Confidence, 0.7) };
        return true;
    }

    private static bool TryCreateCandidate(
        InkMap map,
        int pageIndex,
        LabelDetectionOptions options,
        double scaleX,
        double scaleY,
        PdfRect? rectangle,
        double pageWidth,
        double pageHeight,
        LabelDetectionKind kind,
        out LabelCandidate candidate)
    {
        candidate = null!;

        if (rectangle is null || rectangle.Value.IsEmpty)
        {
            return false;
        }

        var ink = ToPoints(rectangle.Value, scaleX, scaleY);
        var target = options.LabelSize.Aspect;
        var deviation = AspectDeviation(ink.Aspect, target);

        if (deviation > options.AspectTolerance)
        {
            return false;
        }

        if (Math.Min(ink.Width, ink.Height) < options.MinimumSidePoints)
        {
            return false;
        }

        if (!SizeMatchesLabel(ink.Width, ink.Height, options, relaxed: false))
        {
            return false;
        }

        var aspect = ink.Aspect >= 1 ? 1 / target : target;
        var crop = ink.Inflate(options.Margin).FitToAspect(aspect);

        if (crop.X < 0 || crop.Y < 0 || crop.Right > pageWidth || crop.Bottom > pageHeight)
        {
            crop = crop.ShrinkToAspect(aspect, pageWidth, pageHeight);
        }

        crop = crop.ClampTo(pageWidth, pageHeight);

        var covered = Coverage(map, crop, scaleX, scaleY);
        if (covered < options.MinimumInkCoverage)
        {
            return false;
        }

        var border = map.BorderBlankRatio(
            (int)Math.Round(crop.X * scaleX),
            (int)Math.Round(crop.Y * scaleY),
            (int)Math.Round(crop.Right * scaleX),
            (int)Math.Round(crop.Bottom * scaleY));

        var aspectScore = 1 - Math.Clamp(deviation / Math.Max(options.AspectTolerance, 0.001), 0, 1);
        var coverageScore = Math.Clamp(covered / 0.15, 0, 1);
        var confidence = Math.Clamp((0.45 * aspectScore) + (0.25 * coverageScore) + (0.30 * border), 0, 1);

        candidate = new LabelCandidate
        {
            PageIndex = pageIndex,
            CropRect = crop,
            InkRect = ink,
            Kind = kind,
            Confidence = confidence,
            InkCoverage = covered,
        };

        return true;
    }

    private static double Coverage(InkMap map, PdfRect crop, double scaleX, double scaleY)
    {
        var left = (int)Math.Floor(crop.X * scaleX);
        var top = (int)Math.Floor(crop.Y * scaleY);
        var right = (int)Math.Ceiling(crop.Right * scaleX);
        var bottom = (int)Math.Ceiling(crop.Bottom * scaleY);

        var area = (long)Math.Max(0, right - left) * Math.Max(0, bottom - top);
        if (area <= 0)
        {
            return 0;
        }

        var ink = map.CountInk(left, top, right, bottom);
        return (double)ink / area;
    }

    private static PdfRect ToPoints(PdfRect pixels, double scaleX, double scaleY)
        => new(pixels.X / scaleX, pixels.Y / scaleY, pixels.Width / scaleX, pixels.Height / scaleY);

    /// <summary>
    /// Desviación relativa entre la proporción real y la buscada, aceptando también
    /// la etiqueta girada (4×6 y 6×4).
    /// </summary>
    public static double AspectDeviation(double actual, double target)
    {
        if (actual <= 0 || target <= 0)
        {
            return double.MaxValue;
        }

        var direct = Math.Abs(actual - target) / target;
        var rotated = Math.Abs(actual - (1 / target)) * target;
        return Math.Min(direct, rotated);
    }

    private static bool SizeMatchesLabel(double width, double height, LabelDetectionOptions options, bool relaxed = false)
    {
        if (!options.PreferNaturalSize)
        {
            return true;
        }

        var longest = Math.Max(width, height);
        var targetLongest = Math.Max(options.LabelSize.WidthPoints, options.LabelSize.HeightPoints);
        if (longest <= 0 || targetLongest <= 0)
        {
            return false;
        }

        var tolerance = options.SizeTolerance * (relaxed ? 1.6 : 1.0);
        var ratio = longest / targetLongest;
        return ratio <= tolerance && ratio >= 1 / tolerance;
    }

    /// <summary>Ordena las etiquetas en orden de lectura: por página, fila y columna.</summary>
    public static IReadOnlyList<LabelCandidate> Order(IEnumerable<LabelCandidate> candidates)
        => candidates
            .OrderBy(candidate => candidate.PageIndex)
            .ThenBy(candidate => Math.Round(candidate.CropRect.Y / Math.Max(1, candidate.CropRect.Height)))
            .ThenBy(candidate => candidate.CropRect.X)
            .ToList();

    /// <summary>Elimina duplicados que se solapan casi por completo.</summary>
    public static IReadOnlyList<LabelCandidate> Deduplicate(IEnumerable<LabelCandidate> candidates)
    {
        var kept = new List<LabelCandidate>();

        foreach (var candidate in Order(candidates).OrderByDescending(candidate => candidate.Confidence))
        {
            var duplicate = kept.Any(
                other => other.PageIndex == candidate.PageIndex
                    && other.CropRect.IntersectionOverUnion(candidate.CropRect) >= 0.8);

            if (!duplicate)
            {
                kept.Add(candidate);
            }
        }

        return Order(kept);
    }
}
