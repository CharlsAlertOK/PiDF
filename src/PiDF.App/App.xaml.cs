using System.Globalization;
using System.Windows;
using System.Windows.Threading;

namespace PiDF.App;

public partial class App : Application
{
    /// <summary>Archivos pasados en la línea de comandos (asociación de archivos y "Abrir con").</summary>
    public static IReadOnlyList<string> StartupFiles { get; private set; } = [];

    protected override void OnStartup(StartupEventArgs e)
    {
        StartupFiles = e.Args;
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var message = new System.Text.StringBuilder();
        for (var exception = e.Exception; exception is not null; exception = exception.InnerException)
        {
            message.AppendLine(CultureInfo.InvariantCulture, $"{exception.GetType().FullName}: {exception.Message}");
            message.AppendLine(exception.StackTrace);
            message.AppendLine();
        }

        var text = message.ToString().TrimEnd();
        WriteErrorLog(text);

        MessageBox.Show(
            text,
            "πDF — error inesperado",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    private static void WriteErrorLog(string text)
    {
        try
        {
            var directory = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PiDF");
            System.IO.Directory.CreateDirectory(directory);
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(directory, "error.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (System.IO.IOException)
        {
            // Si no se puede escribir el registro, el aviso al usuario ya está dado.
        }
    }
}
