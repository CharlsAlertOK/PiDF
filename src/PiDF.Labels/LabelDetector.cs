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
///   <item>Todo el contenido de la página forma un bloque con la proporción buscada.</item>
///   <item>La hoja se divide por sus zonas en blanco y cada celda se analiza (varias etiquetas).</item>
///   <item>Se ajusta el bloque de contenido a la proporción, como último recurso.</item>
/// </list>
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
        if (gridCandidates.Count >= 2)
        {
            return Order(gridCandidates);
        }

        if (TryDetectContent(map, pageIndex, options, scaleX, scaleY, pageWidth, pageHeight, out var content))
        {
            return [content];
        }

        if (gridCandidates.Count == 1)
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

    private static bool TryDetectWindow(
        InkMap map,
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
    internal static double AspectDeviation(double actual, double target)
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
