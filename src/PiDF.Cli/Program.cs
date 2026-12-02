using System.Globalization;
using PiDF.Core.Imaging;
using PiDF.Pdfium;

namespace PiDF.Cli;

/// <summary>Interfaz de línea de comandos de πDF. Pensada para lotes y automatización.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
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
        if (args.Length < 2)
        {
            return Fail("Falta el archivo de entrada.");
        }

        using var document = PdfiumDocument.LoadFile(args[1]);
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine($"Archivo:  {args[1]}");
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
        if (args.Length < 3)
        {
            return Fail("Uso: pidf render <entrada.pdf> <salida.png> [--page N] [--dpi N]");
        }

        var pageIndex = 0;
        var dpi = 96d;

        for (var index = 3; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--page" when index + 1 < args.Length:
                    pageIndex = int.Parse(args[++index], CultureInfo.InvariantCulture) - 1;
                    break;
                case "--dpi" when index + 1 < args.Length:
                    dpi = double.Parse(args[++index], CultureInfo.InvariantCulture);
                    break;
                default:
                    return Fail($"Argumento no reconocido: {args[index]}");
            }
        }

        using var document = PdfiumDocument.LoadFile(args[1]);
        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            return Fail($"La página {pageIndex + 1} no existe (el documento tiene {document.PageCount}).");
        }

        using var page = document.LoadPage(pageIndex);

        var scale = dpi / 72d;
        var width = Math.Max(1, (int)Math.Ceiling(page.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(page.Height * scale));
        var stride = width * 4;
        var pixels = new byte[stride * height];

        page.RenderPage(pixels, width, height, stride);
        PngWriter.WriteFromBgra(args[2], pixels, width, height, stride);

        Console.WriteLine($"Renderizada la página {pageIndex + 1} a {args[2]} ({width}x{height} px, {dpi:0} ppp).");
        return 0;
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
        Console.WriteLine("Los comandos de edición llegan con los módulos de anotación y páginas.");
        return 0;
    }
}
