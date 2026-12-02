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
                var supportsLabels = SupportsLabelMedia(queue);
                var hint = LabelHints.Any(
                    keyword => queue.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || (queue.QueueDriver?.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));

                result.Add(new PrinterInfo
                {
                    Name = queue.Name,
                    IsDefault = string.Equals(queue.Name, defaultName, StringComparison.OrdinalIgnoreCase),
                    Driver = queue.QueueDriver?.Name,
                    PortName = queue.QueuePort?.Name,
                    IsOffline = queue.IsOffline,
                    IsShared = queue.IsShared,
                    SupportsLabels = supportsLabels || hint,
                });
            }
            catch (Exception exception) when (exception is PrintQueueException or InvalidOperationException)
            {
                // Una impresora desconectada no puede consultarse: se omite.
            }
        }

        return result
            .OrderByDescending(printer => printer.IsDefault)
            .ThenByDescending(printer => printer.SupportsLabels)
            .ThenBy(printer => printer.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Nombre de la impresora predeterminada de Windows.</summary>
    public static string? GetDefaultPrinterName() => TryGetDefaultPrinterName();

    /// <summary>
    /// Sugiere la impresora más adecuada para etiquetas: la guardada por el usuario,
    /// o la primera que admita 4×6, o la predeterminada.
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

        return list.FirstOrDefault(printer => printer.SupportsLabels)
            ?? list.FirstOrDefault(printer => printer.IsDefault)
            ?? list[0];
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
    {
        try
        {
            var capabilities = queue.GetPrintCapabilities();
            foreach (var size in capabilities.PageMediaSizeCapability)
            {
                if (IsFourBySix(size))
                {
                    return true;
                }
            }
        }
        catch (PrintQueueException)
        {
            return false;
        }

        return false;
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
