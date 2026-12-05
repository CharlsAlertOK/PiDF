using PiDF.Ocr.Tesseract;

namespace PiDF.Tests;

/// <summary>
/// El OCR propio de πDF: Tesseract con los datos de idioma que viajan con la aplicación.
/// Estas pruebas no necesitan el motor nativo: comprueban la detección de idiomas y que,
/// cuando hay datos, el reconocimiento devuelve palabras con su caja.
/// </summary>
public sealed class TesseractOcrTests
{
    [Fact]
    public void AnEmptyFolderHasNoLanguages()
    {
        var folder = CreateEmptyFolder();

        Assert.False(TesseractOcrEngine.IsAvailable(folder));
        Assert.Empty(TesseractOcrEngine.Languages(folder));
    }

    [Fact]
    public void AFolderWithoutDataIsNotAvailable()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pidf-sin-datos-" + Guid.NewGuid().ToString("N"));

        Assert.False(TesseractOcrEngine.IsAvailable(folder));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void LanguagesComeFromTheTraineddataFiles()
    {
        var folder = CreateEmptyFolder();
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "spa.traineddata"), [0]);
            File.WriteAllBytes(Path.Combine(folder, "eng.traineddata"), [0]);
            File.WriteAllText(Path.Combine(folder, "notas.txt"), "no es un idioma");

            var languages = TesseractOcrEngine.Languages(folder);

            Assert.Equal(["eng", "spa"], languages);
            Assert.True(TesseractOcrEngine.IsAvailable(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ABlackImageHasNothingToRecognize()
    {
        // Si hay datos de idioma en el equipo, un lienzo en blanco no debe devolver texto.
        if (!TesseractOcrEngine.IsAvailable())
        {
            return;
        }

        const int width = 200;
        const int height = 100;
        var white = new byte[width * height * 4];
        Array.Fill(white, (byte)255);

        using var engine = new TesseractOcrEngine();

        var result = engine.Recognize(white, width, height, TestContext.Current.CancellationToken);

        Assert.Equal(string.Empty, result.Text);
        Assert.Empty(result.Words);
    }

    [Fact]
    public void RecognizesTextAndGivesEachWordItsBox()
    {
        // Solo se ejecuta donde estén los datos (build/fetch-tessdata.ps1).
        if (!TesseractOcrEngine.IsAvailable())
        {
            return;
        }

        const int width = 900;
        const int height = 180;
        var pixels = DrawText("Hola mundo", width, height);

        using var engine = new TesseractOcrEngine();

        var result = engine.Recognize(pixels, width, height, TestContext.Current.CancellationToken);

        Assert.Contains("Hola", result.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mundo", result.Text, StringComparison.OrdinalIgnoreCase);

        var first = result.Words[0];
        Assert.True(first.Width > 0);
        Assert.True(first.Height > 0);
        Assert.InRange(first.Confidence, 0, 1);
    }

    [Fact]
    public void DetectsSomeInstalledLanguage()
    {
        if (!TesseractOcrEngine.IsAvailable())
        {
            return;
        }

        const int width = 900;
        const int height = 180;
        var pixels = DrawText("Factura de la luz", width, height);

        var detected = TesseractOcrEngine.DetectLanguage(pixels, width, height);

        Assert.NotNull(detected);
        Assert.Contains(detected, TesseractOcrEngine.Languages());
    }

    /// <summary>Dibuja texto negro sobre blanco y lo devuelve en BGRA, como lo entrega PDFium.</summary>
    private static byte[] DrawText(string text, int width, int height)
    {
        using var bitmap = new System.Drawing.Bitmap(width, height);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.Clear(System.Drawing.Color.White);
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var font = new System.Drawing.Font(
                "Segoe UI", 48, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel);
            graphics.DrawString(text, font, System.Drawing.Brushes.Black, 40, 50);
        }

        var pixels = new byte[width * height * 4];
        var data = bitmap.LockBits(
            new System.Drawing.Rectangle(0, 0, width, height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);

        try
        {
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return pixels;
    }

    private static string CreateEmptyFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "pidf-ocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
