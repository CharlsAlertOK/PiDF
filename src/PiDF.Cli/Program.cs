using System.Globalization;
using System.IO;
using PiDF.Core.Imaging;
using PiDF.Labels;
using PiDF.Pdfium;
using PiDF.Printing;

namespace PiDF.Cli;

/// <summary>Interfaz de línea de comandos de πDF. Pensada para lotes y automatización.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        try
        {
            if (args.Length == 0)
            {
                return PrintUsage();
            }

            return args[0].ToLowerInvariant() switch
            {
                "info" => Info(args),
                "render" => Render(args),
                "labels" => Labels(args),
                "crop" => Crop(args),
                "print" => Print(args),
                "printers" => Printers(),
                "help" or "--help" or "-h" => PrintUsage(),
                _ => Fail($"Comando desconocido: {args[0]}"),
            };
        }
        catch (PdfiumException exception)
        {
            Console.Error.WriteLine($"Error del motor PDF: {exception.Message}");
            return 2;
        }
        catch (FileNotFoundException exception)
        {
            Console.Error.WriteLine($"No existe el archivo: {exception.FileName}");
            return 3;
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"Error de entrada/salida: {exception.Message}");
            return 4;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private static int Info(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Falta el archivo de entrada.");
        }

        using var document = PdfiumDocument.LoadFile(positional[0]);
        Console.WriteLine($"Archivo:  {positional[0]}");
        Console.WriteLine($"Páginas:  {document.PageCount}");

        for (var index = 0; index < document.PageCount; index++)
        {
            var (width, height) = document.GetPageSize(index);
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  Página {index + 1}: {width:0.##} x {height:0.##} pt"));
        }

        return 0;
    }

    private static int Render(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf render <entrada.pdf> <salida.png> [--page N] [--dpi N]");
        }

        var pageIndex = CommandLine.Integer(args, "--page", 1) - 1;
        var dpi = CommandLine.Double(args, "--dpi", 96);

        using var document = PdfiumDocument.LoadFile(positional[0]);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return Fail($"La página {pageIndex + 1} no existe (el documento tiene {document.PageCount}).");
        }

        using var page = document.LoadPage(pageIndex);

        var width = Math.Max(1, (int)Math.Ceiling(page.Width / 72 * dpi));
        var height = Math.Max(1, (int)Math.Ceiling(page.Height / 72 * dpi));
        var stride = width * 4;
        var pixels = new byte[stride * height];

        page.RenderPage(pixels, width, height, stride);
        PngWriter.WriteFromBgra(positional[1], pixels, width, height, stride);

        Console.WriteLine($"Renderizada la página {pageIndex + 1} a {positional[1]} ({width}x{height} px, {dpi:0} ppp).");
        return 0;
    }

    private static int Labels(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf labels <entrada.pdf> [--out carpeta] [--size 4x6] [--png] [--separate] [--printer nombre] [--print]");
        }

        var input = positional[0];
        var outputDirectory = CommandLine.Value(args, "--out");
        var labelSize = CommandLine.ParseLabelSize(args, LabelSize.FourBySix);
        var margin = CommandLine.Double(args, "--margin", 0);
        var minimumConfidence = CommandLine.Double(args, "--min-confidence", 0.4);
        var dpi = CommandLine.Double(args, "--dpi", 300);
        var exportPng = CommandLine.HasFlag(args, "--png");
        var separate = CommandLine.HasFlag(args, "--separate");
        var print = CommandLine.HasFlag(args, "--print");
        var printerName = CommandLine.Value(args, "--printer");

        var source = File.ReadAllBytes(input);

        using var document = PdfiumDocument.Load(source);
        var options = new LabelDetectionOptions { LabelSize = labelSize, Margin = margin };
        var detected = LabelDetector.DetectDocument(document, options, cancellationToken: CancellationToken.None);
        var labels = LabelDetector.Order(detected.Where(label => label.Confidence >= minimumConfidence)).ToList();

        Console.WriteLine($"Etiquetas de {labelSize}: {labels.Count} encontradas en {document.PageCount} página(s).");

        if (labels.Count == 0)
        {
            Console.WriteLine("No se encontró ninguna etiqueta. Prueba con otro --size o revisa el documento.");
            return 5;
        }

        WriteTable(labels);

        if (outputDirectory is not null)
        {
            Directory.CreateDirectory(outputDirectory);
            var stem = Path.GetFileNameWithoutExtension(input);

            if (separate)
            {
                var documents = LabelExtractor.CreateSeparateDocuments(
                    source,
                    labels,
                    new LabelExportOptions { LabelSize = labelSize });

                for (var index = 0; index < documents.Count; index++)
                {
                    var path = Path.Combine(outputDirectory, $"{stem}-etiqueta-{index + 1:000}.pdf");
                    File.WriteAllBytes(path, documents[index]);
                    Console.WriteLine($"Guardado: {path}");

                    if (exportPng)
                    {
                        var png = Path.ChangeExtension(path, ".png");
                        LabelRasterizer.ExportPng(documents[index], png, dpi);
                        Console.WriteLine($"Guardado: {png}");
                    }
                }
            }
            else
            {
                var combined = LabelExtractor.CreateDocument(
                    source,
                    labels,
                    new LabelExportOptions { LabelSize = labelSize });

                var path = Path.Combine(outputDirectory, $"{stem}-etiquetas.pdf");
                File.WriteAllBytes(path, combined);
                Console.WriteLine($"Guardado: {path}");

                if (exportPng)
                {
                    var paths = LabelRasterizer.ExportAllPng(combined, outputDirectory, $"{stem}-etiqueta", dpi);
                    foreach (var png in paths)
                    {
                        Console.WriteLine($"Guardado: {png}");
                    }
                }
            }
        }

        if (print)
        {
            var combined = LabelExtractor.CreateDocument(
                source,
                labels,
                new LabelExportOptions { LabelSize = labelSize });

            var result = PdfPrinter.Print(
                combined,
                new PrintOptions
                {
                    PrinterName = printerName,
                    LabelSize = labelSize,
                    DocumentName = Path.GetFileName(input),
                });

            Console.WriteLine(result.Message);
            return result.Success ? 0 : 6;
        }

        return 0;
    }

    private static int Crop(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf crop <entrada.pdf> <salida.pdf> --rect x,y,ancho,alto [--page N] [--size 4x6]");
        }

        var rectText = CommandLine.Value(args, "--rect");
        if (string.IsNullOrWhiteSpace(rectText))
        {
            return Fail("Falta --rect x,y,ancho,alto (en puntos).");
        }

        var numbers = rectText.Split(',', StringSplitOptions.TrimEntries);
        if (numbers.Length != 4
            || !double.TryParse(numbers[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !double.TryParse(numbers[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            || !double.TryParse(numbers[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            || !double.TryParse(numbers[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
        {
            return Fail("El rectángulo debe ser cuatro números: x,y,ancho,alto.");
        }

        var pageIndex = CommandLine.Integer(args, "--page", 1) - 1;
        var labelSize = CommandLine.ParseLabelSize(args, LabelSize.FourBySix);
        var source = File.ReadAllBytes(positional[0]);

        var candidate = new LabelCandidate
        {
            PageIndex = pageIndex,
            CropRect = new PdfRect(x, y, width, height),
            InkRect = new PdfRect(x, y, width, height),
            Kind = LabelDetectionKind.Content,
            Confidence = 1,
            InkCoverage = 1,
        };

        var pdf = LabelExtractor.CreateDocument(
            source,
            [candidate],
            new LabelExportOptions { LabelSize = labelSize });

        File.WriteAllBytes(positional[1], pdf);
        Console.WriteLine($"Recorte guardado en {positional[1]} ({labelSize}).");
        return 0;
    }

    private static int Print(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf print <archivo.pdf> [--printer nombre] [--size 4x6] [--copies N]");
        }

        var source = File.ReadAllBytes(positional[0]);
        var labelSizeText = CommandLine.Value(args, "--size");

        var result = PdfPrinter.Print(
            source,
            new PrintOptions
            {
                PrinterName = CommandLine.Value(args, "--printer"),
                LabelSize = labelSizeText is null ? null : CommandLine.ParseLabelSize(args, LabelSize.FourBySix),
                Copies = CommandLine.Integer(args, "--copies", 1),
                Password = CommandLine.Value(args, "--password"),
                DocumentName = Path.GetFileName(positional[0]),
            });

        Console.WriteLine(result.Message);
        return result.Success ? 0 : 6;
    }

    private static int Printers()
    {
        var printers = PrinterService.GetPrinters();
        if (printers.Count == 0)
        {
            Console.WriteLine("No hay impresoras instaladas.");
            return 0;
        }

        foreach (var printer in printers)
        {
            var tags = new List<string>();
            if (printer.IsDefault)
            {
                tags.Add("predeterminada");
            }

            if (printer.SupportsLabels)
            {
                tags.Add("etiquetas");
            }

            if (printer.IsOffline)
            {
                tags.Add("desconectada");
            }

            var suffix = tags.Count == 0 ? string.Empty : $"  [{string.Join(", ", tags)}]";
            Console.WriteLine($"{printer.Name}{suffix}");
            Console.WriteLine($"    controlador: {printer.Driver ?? "?"}   puerto: {printer.PortName ?? "?"}");
        }

        return 0;
    }

    private static void WriteTable(IReadOnlyList<LabelCandidate> labels)
    {
        Console.WriteLine();
        Console.WriteLine("  #  Página   Posición (pt)        Tamaño (pt)       Conf.  Método");
        Console.WriteLine("  -  ------   ------------------   ---------------   -----  ----------------");

        var index = 1;
        foreach (var label in labels)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  {index,2}  {label.PageIndex + 1,6}   ({label.CropRect.X,7:0.#}, {label.CropRect.Y,7:0.#})   {label.CropRect.Width,6:0.#}×{label.CropRect.Height,-6:0.#}   {label.Confidence,5:P0}  {label.Description}"));
            index++;
        }

        Console.WriteLine();
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        PrintUsage();
        return 1;
    }

    private static int PrintUsage()
    {
        Console.WriteLine("πDF — herramientas de línea de comandos");
        Console.WriteLine();
        Console.WriteLine("  pidf info <archivo.pdf>");
        Console.WriteLine("  pidf render <archivo.pdf> <salida.png> [--page N] [--dpi N]");
        Console.WriteLine();
        Console.WriteLine("  pidf labels <archivo.pdf> [opciones]");
        Console.WriteLine("      Detecta etiquetas (por omisión 4x6) en todo el documento.");
        Console.WriteLine("      --out <carpeta>       guarda el resultado");
        Console.WriteLine("      --separate            un PDF por etiqueta");
        Console.WriteLine("      --png                 exporta también PNG");
        Console.WriteLine("      --size 4x6            tamaño buscado (acepta 100x150mm)");
        Console.WriteLine("      --margin <pt>         margen alrededor del contenido");
        Console.WriteLine("      --min-confidence 0.4  confianza mínima");
        Console.WriteLine("      --print               envía las etiquetas a la impresora");
        Console.WriteLine("      --printer <nombre>    impresora destino (si se omite, la predeterminada)");
        Console.WriteLine();
        Console.WriteLine("  pidf crop <archivo.pdf> <salida.pdf> --rect x,y,ancho,alto [--page N] [--size 4x6]");
        Console.WriteLine("  pidf print <archivo.pdf> [--printer nombre] [--size 4x6] [--copies N]");
        Console.WriteLine("  pidf printers");
        return 0;
    }
}
