using System.Globalization;
using System.IO;
using PiDF.Labels;

namespace PiDF.Cli;

/// <summary>Opciones comunes de línea de comandos.</summary>
internal static class CommandLine
{
    /// <summary>Lee <c>--clave valor</c> del arreglo de argumentos.</summary>
    public static string? Value(IReadOnlyList<string> args, string name)
    {
        for (var index = 0; index < args.Count - 1; index++)
        {
            if (string.Equals(args[index], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[index + 1];
            }
        }

        return null;
    }

    public static bool HasFlag(IReadOnlyList<string> args, string name)
        => args.Any(argument => string.Equals(argument, name, StringComparison.OrdinalIgnoreCase));

    public static double Double(IReadOnlyList<string> args, string name, double fallback)
        => double.TryParse(Value(args, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    public static int Integer(IReadOnlyList<string> args, string name, int fallback)
        => int.TryParse(Value(args, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : fallback;

    /// <summary>Acepta <c>4x6</c>, <c>4×6</c> o <c>100x150mm</c>.</summary>
    public static LabelSize ParseLabelSize(IReadOnlyList<string> args, LabelSize fallback)
    {
        var text = Value(args, "--size");
        if (string.IsNullOrWhiteSpace(text))
        {
            return fallback;
        }

        var normalized = text.Replace('×', 'x').Replace('X', 'x').Trim();
        var parts = normalized.Split('x', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return fallback;
        }

        var unitIsMillimetres = normalized.Contains("mm", StringComparison.OrdinalIgnoreCase);

        if (!double.TryParse(parts[0].Replace("mm", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
            || !double.TryParse(parts[1].Replace("mm", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
        {
            return fallback;
        }

        return unitIsMillimetres
            ? LabelSize.FromInches(width / 25.4, height / 25.4)
            : LabelSize.FromInches(width, height);
    }

    /// <summary>Argumentos posicionales, ignorando las parejas <c>--clave valor</c> y los indicadores.</summary>
    public static List<string> Positional(IReadOnlyList<string> args, int skip = 1)
    {
        var result = new List<string>();
        var known =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "--out", "--size", "--margin", "--min-confidence", "--dpi", "--printer",
                "--rect", "--page", "--dpi", "--copies", "--password",
            };

        for (var index = skip; index < args.Count; index++)
        {
            var current = args[index];
            if (current.StartsWith("--", StringComparison.Ordinal))
            {
                if (known.Contains(current))
                {
                    index++;
                }

                continue;
            }

            result.Add(current);
        }

        return result;
    }
}
