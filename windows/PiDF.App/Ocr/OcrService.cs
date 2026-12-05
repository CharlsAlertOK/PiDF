using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace PiDF.App.Ocr;

/// <summary>
/// Reconocimiento de texto con el motor que ya trae Windows (Windows.Media.Ocr).
/// Es offline, gratis y no añade dependencias: usa los paquetes de idioma instalados.
/// </summary>
public static class OcrService
{
    /// <summary>Idiomas disponibles en este equipo, como «es» o «en-US».</summary>
    public static IReadOnlyList<string> AvailableLanguages =>
        OcrEngine.AvailableRecognizerLanguages.Select(language => language.LanguageTag).ToList();

    /// <summary>Indica si el sistema puede reconocer texto (hay al menos un idioma instalado).</summary>
    public static bool IsAvailable => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    /// <summary>
    /// Reconoce el texto de una imagen en BGRA de 32 bits y devuelve una línea por
    /// renglón detectado, en orden de lectura.
    /// </summary>
    public static async Task<string> RecognizeAsync(byte[] bgra, int width, int height, string? languageTag = null)
    {
        ArgumentNullException.ThrowIfNull(bgra);

        if (width <= 0 || height <= 0)
        {
            return string.Empty;
        }

        var engine = CreateEngine(languageTag);
        if (engine is null)
        {
            return string.Empty;
        }

        if (width > OcrEngine.MaxImageDimension || height > OcrEngine.MaxImageDimension)
        {
            throw new InvalidOperationException(
                $"La imagen es demasiado grande para el OCR ({width}×{height} px, máximo {OcrEngine.MaxImageDimension}).");
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            bgra.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(bitmap);

        var lineas = result.Lines
            .Select(line => line.Text.Trim())
            .Where(text => text.Length > 0);

        return string.Join(Environment.NewLine, lineas);
    }

    /// <summary>Una palabra detectada, con su caja en píxeles de la imagen (origen arriba-izquierda).</summary>
    public readonly record struct OcrWordBox(string Text, double Left, double Top, double Width, double Height);

    /// <summary>
    /// Reconoce el texto y devuelve cada palabra con su posición. Es la base de la capa de
    /// texto invisible: así el escaneo se puede buscar y seleccionar.
    /// </summary>
    public static async Task<IReadOnlyList<OcrWordBox>> RecognizeWordsAsync(
        byte[] bgra, int width, int height, string? languageTag = null)
    {
        ArgumentNullException.ThrowIfNull(bgra);

        if (width <= 0 || height <= 0)
        {
            return [];
        }

        var engine = CreateEngine(languageTag);
        if (engine is null)
        {
            return [];
        }

        if (width > OcrEngine.MaxImageDimension || height > OcrEngine.MaxImageDimension)
        {
            throw new InvalidOperationException(
                $"La imagen es demasiado grande para el OCR ({width}×{height} px, máximo {OcrEngine.MaxImageDimension}).");
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            bgra.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(bitmap);

        return result.Lines
            .SelectMany(line => line.Words)
            .Where(word => !string.IsNullOrWhiteSpace(word.Text))
            .Select(word => new OcrWordBox(
                word.Text.Trim(),
                word.BoundingRect.X,
                word.BoundingRect.Y,
                word.BoundingRect.Width,
                word.BoundingRect.Height))
            .ToArray();
    }

    /// <summary>
    /// Elige el motor: el idioma pedido, si no el del sistema, y si no el primero
    /// instalado. Devuelve null cuando no hay ningún paquete de idioma de OCR.
    /// </summary>
    public static OcrEngine? CreateEngine(string? languageTag = null)
    {
        if (!string.IsNullOrWhiteSpace(languageTag))
        {
            try
            {
                var engine = OcrEngine.TryCreateFromLanguage(new Language(languageTag));
                if (engine is not null)
                {
                    return engine;
                }
            }
            catch (ArgumentException)
            {
                // Idioma mal escrito: se sigue con los intentos siguientes.
            }
        }

        return OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.AvailableRecognizerLanguages
                .Select(OcrEngine.TryCreateFromLanguage)
                .FirstOrDefault(engine => engine is not null);
    }
}
