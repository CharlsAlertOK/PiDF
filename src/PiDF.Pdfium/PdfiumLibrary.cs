using PiDF.Pdfium.Interop;

namespace PiDF.Pdfium;

/// <summary>
/// Inicialización global de PDFium. Debe ejecutarse una vez antes de usar cualquier otro tipo.
/// </summary>
public static class PdfiumLibrary
{
    private static readonly object Gate = new();
    private static bool _initialized;

    /// <summary>Inicializa la biblioteca. Es seguro llamarlo varias veces.</summary>
    public static void EnsureInitialized()
    {
        if (Volatile.Read(ref _initialized))
        {
            return;
        }

        lock (Gate)
        {
            if (_initialized)
            {
                return;
            }

            PdfiumNative.FPDF_InitLibrary();
            Volatile.Write(ref _initialized, true);
        }
    }

    /// <summary>Versión del binario nativo en uso, si está disponible en el archivo VERSION junto al ejecutable.</summary>
    public static string? NativeVersion
    {
        get
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "VERSION");
                return File.Exists(path) ? File.ReadAllText(path).Replace('=', '.').Trim() : null;
            }
            catch (IOException)
            {
                return null;
            }
        }
    }
}
