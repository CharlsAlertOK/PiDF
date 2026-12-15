using System.Globalization;
using System.IO;
using PiDF.Core.Imaging;
using PiDF.Labels;
using PiDF.Pdf;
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
                "diagnose" => Diagnose(args),
                "find" => Find(args),
                "text" => Text(args),
                "crop" => Crop(args),
                "merge" => Merge(args),
                "insert" => Insert(args),
                "rotate" => Rotate(args),
                "compare" => Compare(args),
                "image2pdf" => ImageToPdfCommand(args),
                "split" => Split(args),
                "extract" => Extract(args),
                "print" => Print(args),
                "printers" => Printers(),
                "help" or "--help" or "-h" => PrintUsage(),
                _ => Fail($"Comando desconocido: {args[0]}"),
            };
        }
        catch (PdfiumException exception)
        {
            Trace(exception);
            Console.Error.WriteLine($"Error del motor PDF: {exception.Message}");
            return 2;
        }
        catch (FileNotFoundException exception)
        {
            Trace(exception);
            Console.Error.WriteLine($"No existe el archivo: {exception.FileName}");
            return 3;
        }
        catch (IOException exception)
        {
            Trace(exception);
            Console.Error.WriteLine($"Error de entrada/salida: {exception.Message}");
            return 4;
        }
        catch (Exception exception)
        {
            Trace(exception);
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private static void Trace(Exception exception)
    {
        if (Environment.GetEnvironmentVariable("PIDF_TRACE") == "1")
        {
            Console.Error.WriteLine(exception);
        }
    }

    private static int Info(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Falta el archivo de entrada.");
        }

        using var document = PdfiumDocument.LoadFile(positional[0], CommandLine.Value(args, "--password"));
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
            return Fail("Uso: pidf render <entrada.pdf> <salida.png> [--page N] [--dpi N] [--password clave]");
        }

        var pageIndex = CommandLine.Integer(args, "--page", 1) - 1;
        var dpi = CommandLine.Double(args, "--dpi", 96);

        using var document = PdfiumDocument.LoadFile(positional[0], CommandLine.Value(args, "--password"));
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

    private static int Text(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf text <entrada.pdf> [--page N] [--out archivo.txt] [--password clave]");
        }

        var pageNumber = (int)CommandLine.Double(args, "--page", 0);
        var destination = CommandLine.Value(args, "--out");

        using var document = PdfiumDocument.Load(File.ReadAllBytes(positional[0]), CommandLine.Value(args, "--password"));
        var pages = pageNumber > 0
            ? new[] { pageNumber - 1 }
            : Enumerable.Range(0, document.PageCount).ToArray();

        var builder = new System.Text.StringBuilder();
        foreach (var index in pages)
        {
            if (index < 0 || index >= document.PageCount)
            {
                return Fail($"La página {index + 1} no existe.");
            }

            var layout = document.GetTextLayout(index);
            if (destination is null)
            {
                Console.WriteLine($"--- Página {index + 1} ---");
                Console.WriteLine(layout.Text);
            }
            else
            {
                builder.AppendLine(CultureInfo.InvariantCulture, $"--- Página {index + 1} ---").AppendLine(layout.Text);
            }
        }

        if (destination is not null)
        {
            File.WriteAllText(destination, builder.ToString());
            Console.WriteLine($"Texto guardado en {destination}");
        }

        return 0;
    }

    private static int Find(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf find <entrada.pdf> \"texto\" [--case] [--whole] [--password clave]");
        }

        var query = positional[1];
        var matchCase = CommandLine.HasFlag(args, "--case");
        var wholeWord = CommandLine.HasFlag(args, "--whole");

        using var document = PdfiumDocument.Load(File.ReadAllBytes(positional[0]), CommandLine.Value(args, "--password"));

        var hits = new List<PdfSearchHit>();
        for (var pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
        {
            var layout = document.GetTextLayout(pageIndex);
            foreach (var match in layout.Find(query, matchCase, wholeWord))
            {
                hits.Add(new PdfSearchHit(pageIndex, match));
            }
        }

        Console.WriteLine(
            $"{hits.Count} coincidencia(s) de «{query}» en {document.PageCount} página(s).");

        var shown = 0;
        foreach (var hit in hits)
        {
            if (++shown > 40)
            {
                Console.WriteLine($"  … y {hits.Count - 40} más.");
                break;
            }

            var layout = document.GetTextLayout(hit.PageIndex);
            var line = layout.LineAt(hit.Start);
            var context = layout.GetText(line.Start, line.Length).Trim();

            if (context.Length > 90)
            {
                var offset = Math.Max(0, hit.Start - line.Start - 30);
                var length = Math.Min(90, context.Length - offset);
                context = string.Concat("…", context.AsSpan(offset, length), "…");
            }

            Console.WriteLine($"  página {hit.PageIndex + 1}: {context}");
        }

        return hits.Count == 0 ? 5 : 0;
    }

    private static int Diagnose(string[] args)    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf diagnose <entrada.pdf> [--page N] [--size 4x6] [--password clave]");
        }

        var pageNumber = (int)CommandLine.Double(args, "--page", 0);
        var labelSize = CommandLine.ParseLabelSize(args, LabelSize.FourBySix);
        var options = new LabelDetectionOptions { LabelSize = labelSize };

        using var document = PdfiumDocument.Load(File.ReadAllBytes(positional[0]), CommandLine.Value(args, "--password"));
        var pages = pageNumber > 0
            ? new[] { pageNumber - 1 }
            : Enumerable.Range(0, document.PageCount).ToArray();

        Console.WriteLine($"Análisis para etiqueta de {labelSize} (proporción {labelSize.Aspect:0.###}).");

        foreach (var index in pages)
        {
            using var page = document.LoadPage(index);
            Console.WriteLine();
            Console.WriteLine($"Página {index + 1}: {page.Width:0.#} x {page.Height:0.#} pt");

            var blocks = LabelDetector.DescribeBlocks(page, options);
            if (blocks.Count == 0)
            {
                Console.WriteLine("  Sin bloques de contenido.");
                continue;
            }

            Console.WriteLine("  Bloques de tinta (por área):");
            foreach (var block in blocks.Take(12))
            {
                var bounds = block.Bounds;
                var deviation = LabelDetector.AspectDeviation(bounds.Aspect, labelSize.Aspect);
                var verdict = deviation <= options.AspectTolerance
                    ? "proporción válida"
                    : $"descartado (proporción {bounds.Aspect:0.##} vs 2:3)";
                Console.WriteLine(
                    $"    ({bounds.X,6:0.0}, {bounds.Y,6:0.0})  {bounds.Width,6:0.0} x {bounds.Height,6:0.0} pt"
                    + $"  tinta {block.InkDensity * 100,5:0.0} %  desvío {deviation * 100,5:0.0} %  {verdict}");
            }

            var detected = LabelDetector.DetectPage(document, index, options);
            Console.WriteLine(detected.Count == 0
                ? "  Resultado: sin etiqueta."
                : $"  Resultado: {detected.Count} etiqueta(s): " + string.Join(
                    ", ",
                    detected.Select(label => $"{label.Kind} ({label.CropRect.X:0.0}, {label.CropRect.Y:0.0}) {label.CropRect.Width:0.0}x{label.CropRect.Height:0.0} conf {label.Confidence:0.00}")));

            var plausible = blocks
                .Where(block => LabelDetector.AspectDeviation(block.Bounds.Aspect, labelSize.Aspect) <= options.AspectTolerance)
                .Select(block => block.Bounds)
                .ToList();

            if (detected.Count == 0 && plausible.Count > 0)
            {
                var outside = LabelDetector.OutsideInkRatio(page, plausible, options);
                Console.WriteLine(
                    $"  Tinta fuera de esos bloques: {outside:P0} (máximo {options.MaximumOutsideInkRatio:P0}): "
                    + "la página tiene más contenido alrededor, así que es un documento y no una hoja de etiquetas.");
            }
        }

        return 0;
    }

    private static int Labels(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf labels <entrada.pdf> [--out carpeta] [--size 4x6] [--png] [--separate] [--no-rotate] [--printer nombre] [--print] [--password clave]");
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
        var rotate = !CommandLine.HasFlag(args, "--no-rotate");
        var password = CommandLine.Value(args, "--password");
        var exportOptions = new LabelExportOptions { LabelSize = labelSize, RotateToFitLabel = rotate, Password = password };

        var source = File.ReadAllBytes(input);

        using var document = PdfiumDocument.Load(source, password);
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
                    exportOptions);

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
                    exportOptions);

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
                exportOptions);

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
        var rotate = !CommandLine.HasFlag(args, "--no-rotate");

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
            new LabelExportOptions { LabelSize = labelSize, RotateToFitLabel = rotate });

        File.WriteAllBytes(positional[1], pdf);
        Console.WriteLine($"Recorte guardado en {positional[1]} ({labelSize}).");
        return 0;
    }

    /// <summary>Gira una página o todas. <c>--degrees 90|180|270</c>; <c>--all</c> para todas.</summary>
    private static int Rotate(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf rotate <entrada.pdf> <salida.pdf> --degrees 90 [--page N | --all]");
        }

        var degrees = CommandLine.Integer(args, "--degrees", 90);
        if (degrees is not (90 or 180 or 270) && degrees is not (-90 or -180 or -270))
        {
            return Fail("Los grados tienen que ser 90, 180 o 270.");
        }

        var turns = degrees / 90;
        var password = CommandLine.Value(args, "--password");
        var source = File.ReadAllBytes(positional[0]);

        byte[] result;
        if (CommandLine.HasFlag(args, "--all"))
        {
            result = PdfPageOperations.RotateAll(source, turns, password);
        }
        else
        {
            var pageNumber = CommandLine.Integer(args, "--page", 1);
            var total = DocumentTools.CountPages(source, password);
            if (pageNumber < 1 || pageNumber > total)
            {
                return Fail($"La página {pageNumber} no existe; el documento tiene {total}.");
            }

            result = PdfPageOperations.Rotate(source, pageNumber - 1, turns, password);
        }

        File.WriteAllBytes(positional[1], result);
        Console.WriteLine($"Girado {degrees}° y guardado en {positional[1]}.");
        return 0;
    }

    /// <summary>Crea un PDF con una página por cada imagen JPEG.</summary>
    private static int ImageToPdfCommand(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf image2pdf <salida.pdf> <imagen1.jpg> <imagen2.jpg> ...");
        }

        try
        {
            var imagenes = new List<byte[]>(positional.Count - 1);
            for (var index = 1; index < positional.Count; index++)
            {
                imagenes.Add(File.ReadAllBytes(positional[index]));
            }

            var pdf = ImageToPdf.FromJpegs(imagenes);
            File.WriteAllBytes(positional[0], pdf);
            Console.WriteLine($"Guardado: {positional[0]} ({imagenes.Count} página(s)).");
            return 0;
        }
        catch (InvalidOperationException exception)
        {
            return Fail(exception.Message);
        }
    }

    /// <summary>Compara el texto de dos documentos, página a página.</summary>
    private static int Compare(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf compare <a.pdf> <b.pdf> [--password clave]");
        }

        var password = CommandLine.Value(args, "--password");
        var diferencias = PdfComparer.Compare(
            File.ReadAllBytes(positional[0]),
            File.ReadAllBytes(positional[1]),
            password);

        foreach (var pagina in diferencias)
        {
            Console.WriteLine($"Página {pagina.PageNumber}: distinta");

            foreach (var linea in pagina.Removed.Take(10))
            {
                Console.WriteLine($"  - solo en el primero: {linea}");
            }

            foreach (var linea in pagina.Added.Take(10))
            {
                Console.WriteLine($"  + solo en el segundo: {linea}");
            }
        }

        using var documentoA = PdfiumDocument.Load(File.ReadAllBytes(positional[0]), password);
        using var documentoB = PdfiumDocument.Load(File.ReadAllBytes(positional[1]), password);
        var paginas = Math.Max(documentoA.PageCount, documentoB.PageCount);

        Console.WriteLine(diferencias.Count == 0
            ? $"Los dos documentos tienen el mismo texto ({paginas} página(s))."
            : $"{diferencias.Count} de {paginas} página(s) con diferencias.");

        return 0;
    }

    private static int Merge(string[] args)
    {        var positional = CommandLine.Positional(args);
        if (positional.Count < 3)
        {
            return Fail("Uso: pidf merge <salida.pdf> <entrada1.pdf> <entrada2.pdf> ...");
        }

        var documents = new List<byte[]>(positional.Count - 1);
        for (var index = 1; index < positional.Count; index++)
        {
            documents.Add(File.ReadAllBytes(positional[index]));
        }

        var merged = DocumentTools.Merge(documents, CommandLine.Value(args, "--password"));
        File.WriteAllBytes(positional[0], merged);

        Console.WriteLine(
            $"Unido: {positional[0]} ({DocumentTools.CountPages(merged)} páginas de {documents.Count} documento(s)).");
        return 0;
    }

    private static int Insert(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 3)
        {
            return Fail("Uso: pidf insert <salida.pdf> <documento.pdf> <insertar.pdf> --after <página> [--password clave]");
        }

        var afterText = CommandLine.Value(args, "--after");
        if (!int.TryParse(afterText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var after) || after < 0)
        {
            return Fail("Indica después de qué página insertar con --after <número> (0 = al principio).");
        }

        var destino = File.ReadAllBytes(positional[1]);
        var extra = File.ReadAllBytes(positional[2]);

        var resultado = PdfPageOperations.Insert(destino, extra, after, CommandLine.Value(args, "--password"));
        File.WriteAllBytes(positional[0], resultado);

        Console.WriteLine($"Insertado: {positional[0]} ({DocumentTools.CountPages(resultado)} páginas).");
        return 0;
    }

    private static int Extract(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 2)
        {
            return Fail("Uso: pidf extract <entrada.pdf> <salida.pdf> --pages 2-4 [--password clave]");
        }

        var rangeText = CommandLine.Value(args, "--pages");
        if (string.IsNullOrWhiteSpace(rangeText))
        {
            return Fail("Falta --pages, por ejemplo 2-4 (numeración desde 1).");
        }

        var password = CommandLine.Value(args, "--password");
        var source = File.ReadAllBytes(positional[0]);
        var total = DocumentTools.CountPages(source, password);

        if (!TryParsePageRange(rangeText, out var first, out var last))
        {
            return Fail("El rango de páginas debe ser «3» o «2-4».");
        }

        if (first < 1 || first > total || last < first)
        {
            return Fail($"El rango {rangeText} no cabe en el documento, que tiene {total} página(s).");
        }

        var result = DocumentTools.ExtractRange(source, first - 1, Math.Min(last, total) - 1, password);
        File.WriteAllBytes(positional[1], result);
        Console.WriteLine($"Extraído: {positional[1]} ({DocumentTools.CountPages(result)} páginas).");
        return 0;
    }

    private static int Split(string[] args)
    {
        var positional = CommandLine.Positional(args);
        if (positional.Count < 1)
        {
            return Fail("Uso: pidf split <entrada.pdf> --out <carpeta> [--every N] [--password clave]");
        }

        var destination = CommandLine.Value(args, "--out");
        if (string.IsNullOrWhiteSpace(destination))
        {
            return Fail("Falta --out <carpeta>.");
        }

        var every = CommandLine.Integer(args, "--every", 2);
        var password = CommandLine.Value(args, "--password");
        var source = File.ReadAllBytes(positional[0]);
        var parts = DocumentTools.Split(source, every, password);

        Directory.CreateDirectory(destination);
        var baseName = Path.GetFileNameWithoutExtension(positional[0]);

        for (var index = 0; index < parts.Count; index++)
        {
            var name = Path.Combine(destination, $"{baseName}-parte{index + 1:00}.pdf");
            File.WriteAllBytes(name, parts[index]);
            Console.WriteLine($"  {name} ({DocumentTools.CountPages(parts[index])} páginas)");
        }

        Console.WriteLine($"Dividido en {parts.Count} parte(s) en {destination}.");
        return 0;
    }

    /// <summary>Acepta «3» o «2-4».</summary>
    private static bool TryParsePageRange(string text, out int first, out int last)
    {
        first = 0;
        last = 0;

        var pieces = text.Split('-', StringSplitOptions.TrimEntries);
        if (pieces.Length == 1)
        {
            if (!int.TryParse(pieces[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out first))
            {
                return false;
            }

            last = first;
            return true;
        }

        return pieces.Length == 2
            && int.TryParse(pieces[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out first)
            && int.TryParse(pieces[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out last);
    }

    private static int Print(string[] args)
    {        var positional = CommandLine.Positional(args);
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
        Console.WriteLine("  pidf labels <archivo.pdf> [opciones]");        Console.WriteLine("      Detecta etiquetas (por omisión 4x6) en todo el documento.");
        Console.WriteLine("      --out <carpeta>       guarda el resultado");
        Console.WriteLine("      --separate            un PDF por etiqueta");
        Console.WriteLine("      --no-rotate           no girar la etiqueta para que salga derecha");
        Console.WriteLine("      --png                 exporta también PNG");
        Console.WriteLine("      --size 4x6            tamaño buscado (acepta 100x150mm)");
        Console.WriteLine("      --margin <pt>         margen alrededor del contenido");
        Console.WriteLine("      --min-confidence 0.4  confianza mínima");
        Console.WriteLine("      --print               envía las etiquetas a la impresora");
        Console.WriteLine("      --printer <nombre>    impresora destino (si se omite, la predeterminada)");
        Console.WriteLine();
        Console.WriteLine("  pidf crop <archivo.pdf> <salida.pdf> --rect x,y,ancho,alto [--page N] [--size 4x6]");
        Console.WriteLine();
        Console.WriteLine("  pidf rotate <entrada.pdf> <salida.pdf> --degrees 90 [--page N | --all]");
        Console.WriteLine("      Gira una página (o todas con --all) sin tocar el resto.");
        Console.WriteLine("  pidf merge <salida.pdf> <entrada1.pdf> <entrada2.pdf> ...");        Console.WriteLine("      Une varios PDF en uno, en el orden indicado.");
        Console.WriteLine("  pidf insert <salida.pdf> <documento.pdf> <insertar.pdf> --after <página>");
        Console.WriteLine("      Mete todas las páginas del segundo PDF detrás de la página indicada (0 = al principio).");
        Console.WriteLine("  pidf extract <entrada.pdf> <salida.pdf> --pages 2-4 [--password clave]");
        Console.WriteLine("      Saca un documento nuevo con esas páginas (numeración desde 1).");
        Console.WriteLine("  pidf split <entrada.pdf> --out <carpeta> [--every N] [--password clave]");
        Console.WriteLine("      Divide el documento en partes de N páginas (2 por omisión).");
        Console.WriteLine();
        Console.WriteLine("  pidf print <archivo.pdf> [--printer nombre] [--size 4x6] [--copies N]");
        Console.WriteLine("  pidf printers");
        Console.WriteLine();
        Console.WriteLine("  pidf text <archivo.pdf> [--page N] [--out archivo.txt]");
        Console.WriteLine("      Extrae el texto, una sección por página.");
        Console.WriteLine("  pidf find <archivo.pdf> \"texto\" [--case] [--whole]");
        Console.WriteLine("      Busca texto en todas las páginas y muestra la línea donde está.");
        return 0;
    }
}
