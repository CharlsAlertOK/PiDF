using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using PiDF.Ocr;

namespace PiDF.Ocr.Tesseract;

/// <summary>
/// Motor de OCR propio de πDF, basado en Tesseract 5 (Apache-2.0) con Leptonica
/// (BSD-2-Clause). No depende de los paquetes de idioma de Windows: usa los datos de
/// <c>tessdata</c> que viajan con la aplicación.
/// </summary>
/// <remarks>
/// Un <see cref="global::Tesseract.TesseractEngine"/> no es seguro entre hilos, así que las
/// llamadas se serializan con un candado. La aplicación reconoce una página a la vez.
/// </remarks>
public sealed class TesseractOcrEngine : IOcrEngine
{
    /// <summary>Carpeta donde viven los datos de idioma.</summary>
    public const string FolderName = "tessdata";

    private const string TessdataBaseUrl = "https://github.com/tesseract-ocr/tessdata_fast/raw/main";

    private static readonly string[] PreferredLanguages = ["spa", "eng"];

    private readonly global::Tesseract.TesseractEngine _engine;
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <summary>Abre el motor con un idioma concreto.</summary>
    /// <param name="language">Código de idioma (por ejemplo <c>spa</c>). Si falta, se elige solo.</param>
    /// <param name="dataPath">Carpeta de datos. Por defecto, <c>tessdata</c> junto al ejecutable.</param>
    public TesseractOcrEngine(string? language = null, string? dataPath = null)
    {
        DataPath = string.IsNullOrWhiteSpace(dataPath) ? DefaultDataPath() : dataPath;
        Language = string.IsNullOrWhiteSpace(language) ? PickLanguage(DataPath) : language;

        _engine = new global::Tesseract.TesseractEngine(DataPath, Language, global::Tesseract.EngineMode.Default);
    }

    /// <summary>Nombre que se muestra en la aplicación.</summary>
    public string Name => $"Tesseract {Language}";

    /// <summary>Carpeta de datos de idioma en uso.</summary>
    public string DataPath { get; }

    /// <summary>Idioma con el que se reconoce.</summary>
    public string Language { get; }

    /// <summary>Carpeta por defecto: la primera que tenga datos de idioma.</summary>
    /// <remarks>
    /// En un ejecutable de un solo archivo <see cref="AppContext.BaseDirectory"/> apunta a la
    /// carpeta temporal donde se descomprime, así que primero se mira junto al .exe de verdad.
    /// Si no hay datos en ningún sitio se devuelve la carpeta del usuario, que es donde se
    /// pueden descargar.
    /// </remarks>
    public static string DefaultDataPath()
    {
        foreach (var carpeta in CandidatePaths())
        {
            try
            {
                if (Directory.Exists(carpeta) && Directory.EnumerateFiles(carpeta, "*.traineddata").Any())
                {
                    return carpeta;
                }
            }
            catch (IOException)
            {
                // Carpeta ilegible: se prueba la siguiente.
            }
            catch (UnauthorizedAccessException)
            {
                // Carpeta protegida: se prueba la siguiente.
            }
        }

        return WritableDataPath();
    }

    /// <summary>Carpeta del usuario donde se pueden guardar los datos descargados.</summary>
    public static string WritableDataPath()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PiDF",
            FolderName);

    private static IEnumerable<string> CandidatePaths()
    {
        if (Environment.ProcessPath is { Length: > 0 } proceso
            && Path.GetDirectoryName(proceso) is { Length: > 0 } carpetaExe)
        {
            yield return Path.Combine(carpetaExe, FolderName);
        }

        var juntoAlProceso = Path.Combine(AppContext.BaseDirectory, FolderName);
        yield return juntoAlProceso;

        yield return WritableDataPath();
    }

    /// <summary>
    /// Descarga los datos de idioma que falten. Se usan los de <c>tessdata_fast</c>
    /// (Apache-2.0), que son unos pocos megas y van bien para texto escaneado.
    /// </summary>
    /// <returns><c>true</c> si al terminar están todos los datos.</returns>
    public static async Task<bool> DownloadDataAsync(
        string? destination = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var carpeta = string.IsNullOrWhiteSpace(destination) ? WritableDataPath() : destination;

        try
        {
            _ = Directory.CreateDirectory(carpeta);

            using var cliente = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

            foreach (var idioma in PreferredLanguages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var archivo = Path.Combine(carpeta, $"{idioma}.traineddata");
                if (File.Exists(archivo) && new FileInfo(archivo).Length > 0)
                {
                    continue;
                }

                progress?.Report($"Descargando datos de OCR ({idioma})…");

                var direccion = new Uri($"{TessdataBaseUrl}/{idioma}.traineddata");
                var datos = await cliente.GetByteArrayAsync(direccion, cancellationToken).ConfigureAwait(false);
                await File.WriteAllBytesAsync(archivo, datos, cancellationToken).ConfigureAwait(false);
            }

            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or TaskCanceledException)
        {
            progress?.Report($"No se pudieron descargar los datos de OCR: {exception.Message}");
            return false;
        }
    }

    /// <summary>Indica si hay algún idioma instalado en la carpeta de datos.</summary>
    public static bool IsAvailable(string? dataPath = null) => Languages(dataPath).Count > 0;

    /// <summary>Idiomas disponibles en la carpeta de datos.</summary>
    public static IReadOnlyList<string> Languages(string? dataPath = null)
    {
        var path = string.IsNullOrWhiteSpace(dataPath) ? DefaultDataPath() : dataPath;

        try
        {
            return !Directory.Exists(path)
                ? []
                : Directory.EnumerateFiles(path, "*.traineddata")
                    .Select(file => Path.GetFileNameWithoutExtension(file))
                    .Where(code => code.Length > 0)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Prueba los idiomas indicados (o todos los instalados) con la misma imagen y devuelve el
    /// que reconoce con más confianza. Sirve para no obligar al usuario a elegir idioma.
    /// </summary>
    /// <returns>Código del mejor idioma, o <c>null</c> si no hay datos o no se reconoce nada.</returns>
    public static string? DetectLanguage(
        byte[] bgra,
        int width,
        int height,
        IReadOnlyList<string>? candidates = null,
        string? dataPath = null)
    {
        var available = candidates is { Count: > 0 } ? candidates : Languages(dataPath);
        if (available.Count == 0)
        {
            return null;
        }

        string? best = null;
        var bestScore = 0.0;

        foreach (var language in available)
        {
            try
            {
                using var engine = new TesseractOcrEngine(language, dataPath);
                var result = engine.Recognize(bgra, width, height);

                var score = result.Words.Count == 0
                    ? 0
                    : result.Words.Average(word => word.Confidence) * Math.Min(1.0, result.Words.Count / 10.0);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = language;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                // Un idioma roto no debe impedir probar los demás.
            }
        }

        return best;
    }

    /// <summary>Reconoce el texto y devuelve también cada palabra con su caja.</summary>
    public OcrResult Recognize(byte[] bgra, int width, int height, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (width <= 0 || height <= 0 || bgra.Length < (long)width * height * 4)
        {
            return OcrResult.Empty;
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var bitmap = ToBitmap(bgra, width, height);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        var encoded = stream.ToArray();

        lock (_gate)
        {
            using var pix = global::Tesseract.Pix.LoadFromMemory(encoded);
            using var page = _engine.Process(pix);

            cancellationToken.ThrowIfCancellationRequested();

            var words = new List<OcrWord>();
            using (var iterator = page.GetIterator())
            {
                iterator.Begin();
                do
                {
                    if (!iterator.TryGetBoundingBox(global::Tesseract.PageIteratorLevel.Word, out var rect))
                    {
                        continue;
                    }

                    var text = iterator.GetText(global::Tesseract.PageIteratorLevel.Word);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    words.Add(new OcrWord(
                        text.Trim(),
                        rect.X1,
                        rect.Y1,
                        rect.X2 - rect.X1,
                        rect.Y2 - rect.Y1,
                        iterator.GetConfidence(global::Tesseract.PageIteratorLevel.Word) / 100.0));
                }
                while (iterator.Next(global::Tesseract.PageIteratorLevel.Word));
            }

            var fullText = page.GetText() ?? string.Empty;
            var lines = fullText
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            return new OcrResult(string.Join(Environment.NewLine, lines), words);
        }
    }

    /// <summary>Elige el idioma: el del sistema si está instalado, si no español, si no inglés.</summary>
    private static string PickLanguage(string dataPath)
    {
        var available = Languages(dataPath);
        if (available.Count == 0)
        {
            throw new InvalidOperationException(
                $"No hay datos de idioma en {dataPath}. Ejecuta build/fetch-tessdata.ps1.");
        }

        var system = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        foreach (var candidate in new[] { system, "spa", "eng" })
        {
            var match = available.FirstOrDefault(language =>
                string.Equals(language, candidate, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        foreach (var preferred in PreferredLanguages)
        {
            var match = available.FirstOrDefault(language =>
                language.StartsWith(preferred, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return available[0];
    }

    private static Bitmap ToBitmap(byte[] bgra, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            Marshal.Copy(bgra, 0, data.Scan0, width * height * 4);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _engine.Dispose();
    }
}
