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
            BarBackgroundColor = Color.FromArgb("#0D1117"),
            BarTextColor = Colors.White,
        };

        return new Window(_navegacion);
    }

    /// <summary>
    /// Muestra un PDF en el visor y lo apunta en los recientes. La usa también la
    /// apertura desde otra app, que puede llegar antes de que la ventana esté lista.
    /// </summary>
    public async Task AbrirPdfAsync(string nombre, byte[] contenido, bool ofrecerImprimir = false)
    {
        // Primero el historial (usa PDFium en segundo plano) y después el visor,
        // que renderiza al aparecer: así el motor no se toca en dos hilos a la vez.
        try
        {
            await Recientes.GuardarAsync(nombre, contenido);
        }
        catch (Exception)
        {
            // Sin historial se puede seguir viendo el documento.
        }

        ViewerPage? visor = null;

        for (var intento = 0; intento < 20; intento++)
        {
            if (_navegacion is { } navegacion)
            {
                try
                {
                    var pagina = new ViewerPage(nombre, contenido);
                    await MainThread.InvokeOnMainThreadAsync(async () => await navegacion.PushAsync(pagina));
                    visor = pagina;
                    break;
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

        if (visor is null)
        {
            return;
        }

        if (!ofrecerImprimir)
        {
            return;
        }

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var imprimir = await visor.DisplayAlertAsync(
                    "Documento recibido",
                    "¿Lo mandamos a imprimir al PC o solo lo ves?",
                    "Imprimir en el PC",
                    "Solo ver");

                if (imprimir)
                {
                    await visor.ImprimirAsync();
                }
            });
        }
        catch (Exception)
        {
            // Si el aviso falla, el documento ya está abierto y se puede imprimir desde el menú.
        }
    }
}
