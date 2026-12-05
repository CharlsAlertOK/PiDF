using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using PiDF.Ocr;
using PiDF.Ocr.Tesseract;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using OcrResult = PiDF.Ocr.OcrResult;
using OcrWord = PiDF.Ocr.OcrWord;

namespace PiDF.App.Ocr;

/// <summary>
/// Reconocimiento de texto de πDF. Usa el motor propio (Tesseract) y, si no está
/// instalado, el que trae Windows. Así funciona en cualquier equipo sin depender de los
/// paquetes de idioma del sistema.
/// </summary>
public static class OcrService
{
    private static readonly Lazy<string?> OwnEngineProblem = new(ProbeOwnEngine);

    /// <summary>Motor que se está usando: «Tesseract (spa)» o «Windows».</summary>
    public static string EngineName
    {
        get
        {
            if (OwnEngineProblem.Value is not null)
            {
                return "Windows";
            }

            var languages = TesseractOcrEngine.Languages();
            return languages.Count > 0 ? $"Tesseract ({languages[0]})" : "Tesseract";
        }
    }

    /// <summary>Indica si se puede reconocer texto con alguno de los motores.</summary>
    public static bool IsAvailable => OwnEngineProblem.Value is null || WindowsOcrAvailable;

    /// <summary>Motivo por el que no se puede usar el motor propio, si no está disponible.</summary>
    public static string? OwnEngineProblemMessage => OwnEngineProblem.Value;

    /// <summary>Idiomas del motor propio instalados en el equipo.</summary>
    public static IReadOnlyList<string> OwnLanguages => TesseractOcrEngine.Languages();

    /// <summary>Idiomas de Windows instalados, como «es» o «en-US».</summary>
    public static IReadOnlyList<string> WindowsLanguages =>
        WindowsOcrAvailable
            ? OcrEngine.AvailableRecognizerLanguages.Select(language => language.LanguageTag).ToList()
            : [];

    private static bool WindowsOcrAvailable => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    /// <summary>
    /// Reconoce el texto de una imagen en BGRA de 32 bits y devuelve una línea por
    /// renglón detectado, en orden de lectura.
    /// </summary>
    public static async Task<string> RecognizeAsync(byte[] bgra, int width, int height, string? languageTag = null)
    {
        var result = await RecognizeDetailedAsync(bgra, width, height, languageTag).ConfigureAwait(false);
        return result.Text;
    }

    /// <summary>
    /// Reconoce el texto y devuelve cada palabra con su posición: es lo que necesita la
    /// capa de texto invisible.
    /// </summary>
    public static async Task<OcrResult> RecognizeDetailedAsync(
        byte[] bgra, int width, int height, string? languageTag = null)
    {
        ArgumentNullException.ThrowIfNull(bgra);

        if (width <= 0 || height <= 0)
        {
            return OcrResult.Empty;
        }

        if (OwnEngineProblem.Value is null)
        {
            return await Task.Run(() =>
            {
                using var engine = new TesseractOcrEngine(languageTag);
                return engine.Recognize(bgra, width, height);
            }).ConfigureAwait(false);
        }

        return await RecognizeWithWindowsAsync(bgra, width, height, languageTag).ConfigureAwait(false);
    }

    /// <summary>
    /// Palabras detectadas, con su caja en píxeles de la imagen (origen arriba-izquierda).
    /// </summary>
    public static async Task<IReadOnlyList<OcrWord>> RecognizeWordsAsync(
        byte[] bgra, int width, int height, string? languageTag = null)
    {
        var result = await RecognizeDetailedAsync(bgra, width, height, languageTag).ConfigureAwait(false);
        return result.Words;
    }

    /// <summary>
    /// Detecta el idioma probando los que haya instalados con una imagen de la página. Solo
    /// funciona con el motor propio; con el de Windows se usa el idioma del sistema.
    /// </summary>
    public static string? DetectLanguage(byte[] bgra, int width, int height)
    {
        if (OwnEngineProblem.Value is not null)
        {
            return null;
        }

        return TesseractOcrEngine.DetectLanguage(bgra, width, height);
    }

    /// <summary>
    /// Elige el motor de Windows: el idioma pedido, si no el del sistema, y si no el primero
    /// instalado. Devuelve null cuando no hay ningún paquete de idioma de OCR.
    /// </summary>
    public static Windows.Media.Ocr.OcrEngine? CreateWindowsEngine(string? languageTag = null)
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

    private static async Task<OcrResult> RecognizeWithWindowsAsync(
        byte[] bgra, int width, int height, string? languageTag)
    {
        var engine = CreateWindowsEngine(languageTag);
        if (engine is null)
        {
            return OcrResult.Empty;
        }

        if (width > OcrEngine.MaxImageDimension || height > OcrEngine.MaxImageDimension)
        {
            throw new InvalidOperationException(
                $"La imagen es demasiado grande para el OCR ({width}×{height} px, máximo {OcrEngine.MaxImageDimension}).");
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
            bgra.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(bitmap).AsTask().ConfigureAwait(false);

        var words = result.Lines
            .SelectMany(line => line.Words)
            .Where(word => !string.IsNullOrWhiteSpace(word.Text))
            .Select(word => new OcrWord(
                word.Text.Trim(),
                word.BoundingRect.X,
                word.BoundingRect.Y,
                word.BoundingRect.Width,
                word.BoundingRect.Height))
            .ToArray();

        var lines = result.Lines
            .Select(line => line.Text.Trim())
            .Where(text => text.Length > 0);

        return new OcrResult(string.Join(Environment.NewLine, lines), words);
    }

    private static string? ProbeOwnEngine()
    {
        try
        {
            return TesseractOcrEngine.IsAvailable()
                ? null
                : $"No se encontraron los datos de idioma en {TesseractOcrEngine.DefaultDataPath()}. " +
                  "Ejecuta build/fetch-tessdata.ps1.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"No se pudo leer la carpeta de datos de Tesseract: {exception.Message}";
        }
    }
}
