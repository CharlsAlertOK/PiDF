using System.Printing;
using PiDF.Labels;

namespace PiDF.Printing;

/// <summary>Consulta las impresoras del sistema y decide cuál es la de etiquetas.</summary>
public static class PrinterService
{
    private static readonly string[] LabelHints =
    [
        "label", "etiqueta", "zebra", "zpl", "dymo", "brother", "rollo", "godex",
        "tsc", "citizen", "gprinter", "xprinter", "hotsy", "m110", "lp2844",
    ];

    private static readonly string[] LabelOnlyHints =
    [
        "label", "etiqueta", "zebra", "zpl", "dymo", "rollo", "godex",
        "tsc", "citizen", "gprinter", "xprinter", "hotsy", "lp2844",
    ];

    private static readonly string[] VirtualHints =
    [
        "print to pdf", "onenote", "xps document", "microsoft xps", "fax",
        "impresora de pdf", "unidrv", "print to file",
    ];

    /// <summary>Lado máximo (1/96 in) por debajo del cual una impresora parece de etiquetas.</summary>
    private const double SmallMediaLimit = 7.5 * 96;

    /// <summary>Devuelve todas las impresoras instaladas, con la predeterminada marcada.</summary>
    public static IReadOnlyList<PrinterInfo> GetPrinters()
    {
        var result = new List<PrinterInfo>();

        using var server = new LocalPrintServer();
        var defaultName = TryGetDefaultPrinterName();

        foreach (var queue in server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]))
        {
            try
            {
                result.Add(new PrinterInfo
                {
                    Name = queue.Name,
                    IsDefault = string.Equals(queue.Name, defaultName, StringComparison.OrdinalIgnoreCase),
                    Driver = queue.QueueDriver?.Name,
                    PortName = queue.QueuePort?.Name,
                    IsOffline = queue.IsOffline,
                    IsShared = queue.IsShared,
                    Likelihood = Classify(queue),
                });
            }
            catch (Exception exception) when (exception is PrintQueueException or InvalidOperationException)
            {
                // Una impresora desconectada no puede consultarse: se omite.
            }
        }

        return result
            .OrderByDescending(printer => printer.IsDefault)
            .ThenByDescending(printer => printer.Likelihood)
            .ThenBy(printer => printer.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Nombre de la impresora predeterminada de Windows.</summary>
    public static string? GetDefaultPrinterName() => TryGetDefaultPrinterName();

    /// <summary>
    /// Sugiere la impresora más adecuada para etiquetas: la guardada por el usuario,
    /// la que solo admite medios pequeños y, en último caso, la predeterminada.
    /// </summary>
    public static PrinterInfo? SuggestLabelPrinter(IEnumerable<PrinterInfo> printers, string? preferredName)
    {
        var list = printers.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferredName))
        {
            var preferred = list.FirstOrDefault(
                printer => string.Equals(printer.Name, preferredName, StringComparison.OrdinalIgnoreCase));

            if (preferred is not null)
            {
                return preferred;
            }
        }

        return list.Where(printer => !printer.IsVirtual)
            .OrderByDescending(printer => printer.Likelihood)
            .ThenByDescending(printer => printer.IsDefault)
            .FirstOrDefault() ?? list[0];
    }

    private static string? TryGetDefaultPrinterName()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.DefaultPrintQueue?.FullName;
        }
        catch (PrintSystemException)
        {
            return null;
        }
    }

    private static bool SupportsLabelMedia(PrintQueue queue)
        => Classify(queue) >= LabelLikelihood.Medium;

    /// <summary>
    /// Clasifica la impresora como candidata a etiquetas.
    /// Se comprobó con equipos reales: las impresoras de documentos publican medios
    /// grandes (hasta 17 o 46 pulgadas) y los controladores térmicos suelen no
    /// publicar ningún tamaño, así que «admitir 4×6» por sí solo no sirve.
    /// </summary>
    private static LabelLikelihood Classify(PrintQueue queue)
    {
        var name = queue.Name ?? string.Empty;
        var driver = queue.QueueDriver?.Name ?? string.Empty;
        var haystack = $"{name} {driver}";

        if (VirtualHints.Any(keyword => haystack.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
        {
            return LabelLikelihood.None;
        }

        if (LabelOnlyHints.Any(keyword => haystack.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
        {
            return LabelLikelihood.High;
        }

        try
        {
            var capabilities = queue.GetPrintCapabilities();
            var sizes = capabilities.PageMediaSizeCapability
                .Where(size => size.Width is > 0 && size.Height is > 0)
                .ToList();

            if (sizes.Count == 0)
            {
                // Sin tamaños publicados: habitual en controladores térmicos.
                return LabelLikelihood.Medium;
            }

            var longest = sizes.Max(size => Math.Max(size.Width ?? 0, size.Height ?? 0));
            if (longest <= SmallMediaLimit)
            {
                return LabelLikelihood.High;
            }

            return LabelLikelihood.Low;
        }
        catch (PrintQueueException)
        {
            return LabelLikelihood.Low;
        }
    }

    private static bool IsFourBySix(PageMediaSize size)
    {
        var width = size.Width ?? 0;
        var height = size.Height ?? 0;

        if (width <= 0 || height <= 0)
        {
            return false;
        }

        // 4 y 6 pulgadas en unidades de 1/96 de pulgada.
        const double fourInches = LabelSize.PointsPerInch / 72 * 96 * 4;
        const double sixInches = LabelSize.PointsPerInch / 72 * 96 * 6;
        const double tolerance = 0.12;

        return IsClose(width, fourInches, tolerance) && IsClose(height, sixInches, tolerance)
            || IsClose(width, sixInches, tolerance) && IsClose(height, fourInches, tolerance);
    }

    private static bool IsClose(double value, double target, double tolerance)
        => Math.Abs(value - target) <= target * tolerance;
}
