using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PiDF.App.Settings;

/// <summary>Un documento abierto hace poco, con el sitio del que salió.</summary>
public sealed class RecentDocument
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Ruta en el equipo, si se abrió desde un archivo.</summary>
    public string? Path { get; set; }

    /// <summary>Ruta dentro del depósito de la nube, si vino de allí.</summary>
    public string? CloudStoragePath { get; set; }

    /// <summary><c>local</c> o <c>nube</c>.</summary>
    public string Origin { get; set; } = "local";

    public DateTimeOffset OpenedAt { get; set; }

    [JsonIgnore]
    public string OriginText => Origin == "nube" ? "Nube" : "Este equipo";

    [JsonIgnore]
    public string Detail => $"{OriginText} · {OpenedAt.ToLocalTime():g}";

    [JsonIgnore]
    public string Icon => Origin == "nube" ? "\uE753" : "\uE8A5";
}

/// <summary>
/// Historial de los últimos documentos abiertos, en %LOCALAPPDATA%\PiDF\recent.json.
/// Se guarda el nombre, de dónde salió y cuándo, para pintarlo en el inicio.
/// </summary>
public static class RecentDocuments
{
    private const int Maximo = 15;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static string FilePath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PiDF",
        "recent.json");

    public static List<RecentDocument> Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<RecentDocument>>(File.ReadAllText(FilePath), Options) ?? [];
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            return [];
        }
    }

    public static void Save(IEnumerable<RecentDocument> items)
    {
        try
        {
            var path = FilePath;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(items, Options));
        }
        catch (IOException)
        {
            // Sin historial se puede seguir trabajando.
        }
    }
}
