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

    /// <summary>
    /// Impresora de etiquetas preferida. Vacío hace que se pregunte la primera vez y se
    /// recuerde lo que elija el usuario.
    /// </summary>
    public string? LabelPrinter { get; set; }

    /// <summary>
    /// Impresora para documentos normales (carta, A4). Vacío usa la predeterminada de Windows.
    /// </summary>
    public string? DocumentPrinter { get; set; }

    /// <summary>
    /// Nombre con el que el usuario conoce cada impresora, por nombre real. Sirve para verlas
    /// como «Etiquetas del almacén» en la nube en vez del nombre largo del controlador.
    /// </summary>
    public Dictionary<string, string> PrinterNames { get; set; } = [];

    /// <summary>Alias de una impresora, o su nombre real si no tiene.</summary>
    public string PrinterNameOf(string realName)
        => PrinterNames.TryGetValue(realName, out var alias) && !string.IsNullOrWhiteSpace(alias)
            ? alias
            : realName;

    /// <summary>Guarda el alias de una impresora. Vacío lo borra.</summary>
    public void StorePrinterName(string realName, string? alias)
    {
        if (string.IsNullOrWhiteSpace(alias) || string.Equals(alias, realName, StringComparison.OrdinalIgnoreCase))
        {
            _ = PrinterNames.Remove(realName);
        }
        else
        {
            PrinterNames[realName] = alias.Trim();
        }

        Save();
    }

    /// <summary>Tamaño de etiqueta elegido, como «ancho x alto» en puntos (por ejemplo 288x432).</summary>
    public string? LabelSize { get; set; }

    /// <summary>Margen alrededor del contenido detectado, en puntos.</summary>
    public double LabelMargin { get; set; }

    /// <summary>Tema de la interfaz: <c>dark</c>, <c>light</c> o <c>system</c>.</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>Dirección del proyecto de Supabase, por ejemplo <c>https://abcd.supabase.co</c>.</summary>
    public string? CloudUrl { get; set; }

    /// <summary>Clave pública (anon) del proyecto de Supabase.</summary>
    public string? CloudAnonKey { get; set; }

    /// <summary>Correo con el que se inició sesión la última vez.</summary>
    public string? CloudEmail { get; set; }

    /// <summary>Token de renovación, para no pedir la contraseña cada vez.</summary>
    public string? CloudRefreshToken { get; set; }

    /// <summary>
    /// Clave propia de este equipo, para poder cerrarle la sesión desde otro sitio.
    /// Se genera la primera vez y no cambia.
    /// </summary>
    public string? CloudDeviceKey { get; set; }

    /// <summary>Servidor de impresión activo al arrancar.</summary>
    public bool CloudServerEnabled { get; set; }

    /// <summary>Borrar el archivo de la nube en cuanto se imprima.</summary>
    public bool CloudDeleteAfterPrinting { get; set; }

    [JsonIgnore]
    public static string SettingsPath
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PiDF",
            "settings.json");

    /// <summary>Tamaño de etiqueta efectivo, con 4×6 como valor por omisión.</summary>
    public PiDF.Labels.LabelSize ResolveLabelSize()
    {
        if (!string.IsNullOrWhiteSpace(LabelSize))
        {
            var normalized = LabelSize.Replace('×', 'x').Replace('X', 'x');
            var parts = normalized.Split('x');

            if (parts.Length == 2
                && double.TryParse(parts[0], out var width)
                && double.TryParse(parts[1], out var height)
                && width > 0
                && height > 0)
            {
                return new PiDF.Labels.LabelSize(width, height);
            }
        }

        return PiDF.Labels.LabelSize.FourBySix;
    }

    /// <summary>Guarda el tamaño de etiqueta en el formato que entiende <see cref="ResolveLabelSize"/>.</summary>
    public void StoreLabelSize(PiDF.Labels.LabelSize size)
        => LabelSize = $"{size.WidthPoints:0}x{size.HeightPoints:0}";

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