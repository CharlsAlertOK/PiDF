using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PiDF.App.Settings;

/// <summary>Preferencias del usuario, guardadas en %LOCALAPPDATA%\PiDF.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Impresora de etiquetas preferida. Vacío usa la predeterminada de Windows.</summary>
    public string? LabelPrinter { get; set; }

    /// <summary>Tamaño de etiqueta elegido, por ejemplo <c>4x6</c>.</summary>
    public string? LabelSize { get; set; }

    /// <summary>Margen alrededor del contenido detectado, en puntos.</summary>
    public double LabelMargin { get; set; }

    /// <summary>Tema de la interfaz: <c>dark</c>, <c>light</c> o <c>system</c>.</summary>
    public string Theme { get; set; } = "dark";

    [JsonIgnore]
    public static string SettingsPath
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PiDF",
            "settings.json");

    public static AppSettings Load()
    {
        try
        {
            var path = SettingsPath;
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), SerializerOptions)
                ?? new AppSettings();
        }
        catch (IOException)
        {
            return new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            var path = SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, SerializerOptions));
        }
        catch (IOException)
        {
            // Las preferencias no son críticas: si fallan se mantienen los valores por omisión.
        }
    }
}
