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
        MessageBox.Show(
            $"{e.Exception.Message}\n\n{e.Exception.GetType().FullName}",
            "πDF — error inesperado",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }
}
