using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using PiDF.Annotations;

namespace PiDF.App.Services;

/// <summary>
/// Guarda la firma dibujada con el ratón para poder estamparla otra vez sin volver a
/// dibujarla. Vive en la carpeta local del usuario, no viaja con el documento.
/// </summary>
public static class SignatureStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Ruta del archivo donde se guarda la última firma.</summary>
    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PiDF",
        "firma.json");

    /// <summary>Tamaño del área donde se dibujó, en píxeles de pantalla.</summary>
    public static (double Width, double Height) LoadSize()
    {
        var file = TryRead();
        return file is null ? (560, 200) : (file.Width, file.Height);
    }

    /// <summary>Devuelve la firma guardada, o <c>null</c> si no hay ninguna.</summary>
    public static IReadOnlyList<IReadOnlyList<AnnotationPoint>>? Load()
    {
        var file = TryRead();
        if (file?.Strokes is not { Count: > 0 } strokes)
        {
            return null;
        }

        return strokes
            .Where(stroke => stroke.Count > 1)
            .Select(stroke => (IReadOnlyList<AnnotationPoint>)stroke
                .Select(point => new AnnotationPoint(point.X, point.Y))
                .ToArray())
            .ToArray();
    }

    /// <summary>Guarda la firma para reutilizarla.</summary>
    public static void Save(double width, double height, IReadOnlyList<IReadOnlyList<AnnotationPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);

        var file = new SignatureFile(
            width,
            height,
            strokes.Select(stroke => stroke.Select(point => new PointDto(point.X, point.Y)).ToList()).ToList());

        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(file, JsonOptions));
    }

    private static SignatureFile? TryRead()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SignatureFile>(File.ReadAllText(FilePath), JsonOptions);
        }
        catch (Exception exception) when (exception is IOException or JsonException or NotSupportedException)
        {
            // Una firma ilegible no debe impedir firmar: se ignora y se pide dibujarla.
            return null;
        }
    }

    private sealed record SignatureFile(double Width, double Height, List<List<PointDto>> Strokes);

    private sealed record PointDto(double X, double Y);
}
