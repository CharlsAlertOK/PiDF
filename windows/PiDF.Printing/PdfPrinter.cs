using System.IO;
using System.Printing;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PiDF.Labels;
using PiDF.Pdfium;

namespace PiDF.Printing;

/// <summary>Resultado de un trabajo de impresión.</summary>
public sealed record PrintResult(bool Success, int Pages, string Message);

/// <summary>
/// Imprime documentos PDF a tamaño exacto. El contenido se rasteriza a la
/// resolución de la impresora y se coloca en una página del tamaño pedido, de modo
/// que una etiqueta de 4×6 sale a 4×6 sin escalados inesperados del controlador.
/// </summary>
public static class PdfPrinter
{
    private const double DipPerPoint = 96.0 / 72.0;

    /// <summary>Imprime el PDF indicado. Si <see cref="PrintOptions.ShowDialog"/> está activo muestra el diálogo.</summary>
    public static PrintResult Print(byte[] pdf, PrintOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        var settings = options ?? new PrintOptions();

        // WPF exige un hilo STA; el hilo principal de una consola no lo es.
        return RunSta(() => PrintCore(pdf, settings));
    }

    private static PrintResult PrintCore(byte[] pdf, PrintOptions settings)
    {
        using var document = PdfiumDocument.Load(pdf, settings.Password);

        if (settings.ShowDialog)
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true)
            {
                return new PrintResult(false, 0, "Impresión cancelada.");
            }

            using var dialogQueue = new LocalPrintServer().GetPrintQueue(dialog.PrintQueue.FullName);
            var dialogTicket = dialog.PrintTicket ?? dialogQueue.DefaultPrintTicket;
            return PrintPages(document, dialogQueue, dialogTicket, settings);
        }

        using var server = new LocalPrintServer();
        var queue = string.IsNullOrWhiteSpace(settings.PrinterName)
            ? server.DefaultPrintQueue
            : server.GetPrintQueue(settings.PrinterName);

        if (queue is null)
        {
            return new PrintResult(false, 0, "No hay ninguna impresora disponible.");
        }

        var ticket = settings.Ticket ?? BuildTicket(queue, settings);
        return PrintPages(document, queue, ticket, settings);
    }

    private static T RunSta<T>(Func<T> action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return action();
        }

        T result = default!;
        ExceptionDispatchInfo? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        })
        {
            IsBackground = true,
            Name = "πDF print",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        failure?.Throw();
        return result;
    }

    private static PrintResult PrintPages(
        PdfiumDocument document,
        PrintQueue queue,
        PrintTicket? ticket,
        PrintOptions options)
    {
        if (document.PageCount == 0)
        {
            return new PrintResult(false, 0, "El documento no tiene páginas.");
        }

        try
        {
            var fixedDocument = new FixedDocument();
            fixedDocument.DocumentPaginator.PageSize = PageSizeOf(document, options);

            for (var copy = 0; copy < Math.Max(1, options.Copies); copy++)
            {
                for (var index = 0; index < document.PageCount; index++)
                {
                    var page = BuildPage(document, index, options);
                    var content = new PageContent();
                    ((IAddChild)content).AddChild(page);
                    fixedDocument.Pages.Add(content);
                }
            }

            var writer = PrintQueue.CreateXpsDocumentWriter(queue);
            if (ticket is not null)
            {
                writer.Write(fixedDocument, ticket);
            }
            else
            {
                writer.Write(fixedDocument);
            }

            var name = string.IsNullOrWhiteSpace(options.DocumentName) ? "πDF" : options.DocumentName;
            return new PrintResult(
                true,
                fixedDocument.Pages.Count,
                $"Enviadas {fixedDocument.Pages.Count} página(s) a «{queue.Name}» ({name}).");
        }
        catch (PrintSystemException exception)
        {
            return new PrintResult(false, 0, $"La impresora rechazó el trabajo: {exception.Message}");
        }
        catch (IOException exception)
        {
            return new PrintResult(false, 0, $"Error de comunicación con la impresora: {exception.Message}");
        }
    }

    /// <summary>
    /// Ajusta el papel del ticket al tamaño de la etiqueta conservando lo demás que haya
    /// elegido el usuario en el diálogo (copias, calidad, bandeja). Si el controlador no
    /// admite ese tamaño se deja el ticket como estaba.
    /// </summary>
    public static PrintTicket TicketForLabel(PrintTicket ticket, LabelSize size)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        try
        {
            var ajustado = ticket.Clone();

            // PageMediaSize va en unidades de 1/96 de pulgada.
            ajustado.PageMediaSize = new PageMediaSize(
                size.WidthPoints * DipPerPoint,
                size.HeightPoints * DipPerPoint);

            return ajustado;
        }
        catch (Exception exception) when (exception is PrintSystemException or ArgumentException or InvalidOperationException)
        {
            return ticket;
        }
    }

    private static Size PageSizeOf(PdfiumDocument document, PrintOptions options)
    {
        if (options.LabelSize is { } label)
        {
            return new Size(label.WidthPoints * DipPerPoint, label.HeightPoints * DipPerPoint);
        }

        var (width, height) = document.GetPageSize(0);
        return new Size(width * DipPerPoint, height * DipPerPoint);
    }

    private static FixedPage BuildPage(PdfiumDocument document, int pageIndex, PrintOptions options)
    {
        var (pageWidthPt, pageHeightPt) = document.GetPageSize(pageIndex);
        var widthPt = options.LabelSize?.WidthPoints ?? pageWidthPt;
        var heightPt = options.LabelSize?.HeightPoints ?? pageHeightPt;

        var rotate = options.AutoRotate && options.LabelSize is not null && IsLandscape(pageWidthPt, pageHeightPt) != IsLandscape(widthPt, heightPt);

        var dpi = Math.Clamp(options.Dpi, 96, 1200);
        var pixelWidth = Math.Max(1, (int)Math.Ceiling(widthPt / 72 * dpi));
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(heightPt / 72 * dpi));

        var source = RenderPage(document, pageIndex, pixelWidth, pixelHeight, rotate);

        var page = new FixedPage
        {
            Width = widthPt * DipPerPoint,
            Height = heightPt * DipPerPoint,
            Background = Brushes.White,
        };

        var image = new Image
        {
            Source = source,
            Stretch = Stretch.Fill,
            Width = page.Width,
            Height = page.Height,
        };

        FixedPage.SetLeft(image, 0);
        FixedPage.SetTop(image, 0);
        page.Children.Add(image);

        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return page;
    }

    private static BitmapSource RenderPage(
        PdfiumDocument document,
        int pageIndex,
        int pixelWidth,
        int pixelHeight,
        bool rotate)
    {
        using var page = document.LoadPage(pageIndex);

        var stride = pixelWidth * 4;
        var pixels = new byte[stride * pixelHeight];

        if (rotate)
        {
            page.RenderPage(pixels, pixelWidth, pixelHeight, stride);
            var rotated = RotateQuarterTurn(pixels, pixelWidth, pixelHeight, quarterTurns: 1);
            var rotatedBitmap = BitmapSource.Create(
                rotated.Width,
                rotated.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                rotated.Pixels,
                rotated.Width * 4);

            rotatedBitmap.Freeze();
            return rotatedBitmap;
        }

        page.RenderPage(pixels, pixelWidth, pixelHeight, stride);

        var bitmap = BitmapSource.Create(
            pixelWidth,
            pixelHeight,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);

        bitmap.Freeze();
        return bitmap;
    }

    private static (byte[] Pixels, int Width, int Height) RotateQuarterTurn(
        byte[] pixels,
        int width,
        int height,
        int quarterTurns)
    {
        switch (quarterTurns % 4)
        {
            case 1:
            {
                var result = new byte[pixels.Length];
                var newWidth = height;
                var newHeight = width;

                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var source = ((y * width) + x) * 4;
                        var targetX = height - 1 - y;
                        var targetY = x;
                        var target = ((targetY * newWidth) + targetX) * 4;

                        result[target] = pixels[source];
                        result[target + 1] = pixels[source + 1];
                        result[target + 2] = pixels[source + 2];
                        result[target + 3] = pixels[source + 3];
                    }
                }

                return (result, newWidth, newHeight);
            }

            default:
                return (pixels, width, height);
        }
    }

    private static bool IsLandscape(double width, double height) => width > height;

    private static PrintTicket? BuildTicket(PrintQueue queue, PrintOptions options)
    {
        try
        {
            var baseTicket = queue.DefaultPrintTicket ?? new PrintTicket();
            var ticket = baseTicket.Clone();

            if (options.LabelSize is { } label)
            {
                var widthDip = label.WidthPoints * DipPerPoint;
                var heightDip = label.HeightPoints * DipPerPoint;
                ticket.PageMediaSize = ResolveMediaSize(queue, widthDip, heightDip);
                ticket.PageOrientation = widthDip > heightDip ? PageOrientation.Landscape : PageOrientation.Portrait;
            }

            ticket.CopyCount = Math.Max(1, options.Copies);
            return ticket;
        }
        catch (PrintQueueException)
        {
            return null;
        }
    }

    private static PageMediaSize ResolveMediaSize(PrintQueue queue, double widthDip, double heightDip)
    {
        try
        {
            var capabilities = queue.GetPrintCapabilities();
            foreach (var candidate in capabilities.PageMediaSizeCapability)
            {
                var width = candidate.Width ?? 0;
                var height = candidate.Height ?? 0;

                var matches = IsClose(width, widthDip) && IsClose(height, heightDip);
                var matchesRotated = IsClose(width, heightDip) && IsClose(height, widthDip);

                if (matches || matchesRotated)
                {
                    return candidate;
                }
            }
        }
        catch (PrintQueueException)
        {
            // Sin capacidades: se usa el tamaño personalizado.
        }

        return new PageMediaSize(widthDip, heightDip);
    }

    private static bool IsClose(double value, double target)
        => target > 0 && Math.Abs(value - target) <= target * 0.05;
}
