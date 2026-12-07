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
        // --log CARPETA: los registros van ahí. Sirve para leerlos desde el equipo real
        // cuando la app se ejecuta dentro de Windows Sandbox.
        for (var i = 0; i < e.Args.Length - 1; i++)
        {
            if (string.Equals(e.Args[i], "--log", StringComparison.OrdinalIgnoreCase))
            {
                PiDF.App.Services.AppLog.Folder = e.Args[i + 1];
            }
        }

        StartupFiles = e.Args.Where(argumento => !argumento.StartsWith("--", StringComparison.Ordinal)).ToArray();
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        // Lo que se cae en un hilo de fondo no pasa por el manejador de la interfaz: sin esto,
        // la ventana desaparecía sin dejar rastro en el registro.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                WriteErrorLog("hilo de fondo:\r\n" + Describe(exception));
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteErrorLog("tarea sin observar:\r\n" + Describe(args.Exception));
            args.SetObserved();
        };
    }

    private static string Describe(Exception exception)
    {
        var message = new System.Text.StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            message.AppendLine(CultureInfo.InvariantCulture, $"{current.GetType().FullName}: {current.Message}");
            message.AppendLine(current.StackTrace);
            message.AppendLine();
        }

        return message.ToString().TrimEnd();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var text = Describe(e.Exception);
        WriteErrorLog(text);

        MessageBox.Show(
            text,
            "πDF — error inesperado",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    private static void WriteErrorLog(string text)
        => PiDF.App.Services.AppLog.Write("error.log", text);
}
