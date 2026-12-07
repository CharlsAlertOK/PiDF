using System.IO;

namespace PiDF.App.Services;

/// <summary>
/// Dónde se escriben los registros de πDF. Por omisión, en %LOCALAPPDATA%\PiDF; con
/// <c>--log CARPETA</c> se escribe ahí, que es lo que permite leerlos desde fuera cuando la
/// app corre dentro de Windows Sandbox.
/// </summary>
public static class AppLog
{
    /// <summary>Carpeta indicada con <c>--log</c>, si la hay.</summary>
    public static string? Folder { get; set; }

    public static string Resolve()
        => string.IsNullOrWhiteSpace(Folder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PiDF")
            : Folder;

    /// <summary>Añade una línea con fecha al registro indicado. Nunca lanza.</summary>
    public static void Write(string fileName, string text)
    {
        try
        {
            var carpeta = Resolve();
            Directory.CreateDirectory(carpeta);

            File.AppendAllText(
                Path.Combine(carpeta, fileName),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {text}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Un registro que falla no debe tumbar la app ni molestar al usuario.
        }
    }
}
