using Android.App;
using Android.Content;
using Android.Content.PM;

namespace PiDF.Mobile;

// Además de arrancar sola, πDF acepta PDF de otras apps: así puede quedar como
// visor por defecto del teléfono.
[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize
        | ConfigChanges.Orientation
        | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Density)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = "content",
    DataMimeType = "application/pdf")]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault },
    DataScheme = "file",
    DataMimeType = "application/pdf")]
[IntentFilter(
    new[] { Intent.ActionSend },
    Categories = new[] { Intent.CategoryDefault },
    DataMimeType = "application/pdf")]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // La barra de estado, del mismo tono que la app.
        Window?.SetStatusBarColor(Android.Graphics.Color.ParseColor("#0D1117"));

        _ = AbrirDelIntentoAsync(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        _ = AbrirDelIntentoAsync(intent);
    }

    /// <summary>Abre en el visor el PDF con el que otra app nos ha abierto a nosotros.</summary>
    private static async Task AbrirDelIntentoAsync(Intent? intent)
    {
        var (nombre, contenido, compartido) = await PdfIntent.LeerAsync(intent);

        if (nombre is null || contenido is null)
        {
            if (PdfIntent.UltimoError is { } error)
            {
                await AvisarAsync(error);
            }

            return;
        }

        if (Microsoft.Maui.Controls.Application.Current is App aplicacion)
        {
            await aplicacion.AbrirPdfAsync(nombre, contenido, compartido);
        }
    }

    private static async Task AvisarAsync(string mensaje)
    {
        try
        {
            var pagina = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Page;
            if (pagina is not null)
            {
                await pagina.DisplayAlertAsync("No se pudo abrir", mensaje, "Vale");
            }
        }
        catch (Exception)
        {
            // Si no hay ventana todavía, el aviso se pierde: no es grave.
        }
    }
}
