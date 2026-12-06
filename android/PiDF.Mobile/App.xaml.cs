using PiDF.Mobile.Views;

namespace PiDF.Mobile;

public partial class App : Application
{
    private NavigationPage? _navegacion;

    public App()
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        _navegacion = new NavigationPage(new StartPage())
        {
            BarBackgroundColor = Color.FromArgb("#10141A"),
            BarTextColor = Colors.White,
        };

        return new Window(_navegacion);
    }

    /// <summary>
    /// Muestra un PDF en el visor. La usa también la apertura desde otra app, que
    /// puede llegar antes de que la ventana esté lista para navegar.
    /// </summary>
    public async Task AbrirPdfAsync(string nombre, byte[] contenido)
    {
        for (var intento = 0; intento < 20; intento++)
        {
            if (_navegacion is { } navegacion)
            {
                try
                {
                    await MainThread.InvokeOnMainThreadAsync(async () => await navegacion.PushAsync(new ViewerPage(nombre, contenido)));
                    return;
                }
                catch (Exception)
                {
                    if (intento == 19)
                    {
                        return;
                    }
                }
            }

            await Task.Delay(150);
        }
    }
}
