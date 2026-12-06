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
        // Antes de base.OnCreate: la pantalla de inicio aparece dentro de esa
        // llamada y necesita encontrar ya el PDF con el que nos han abierto.
        PdfIntent.Revisar(Intent);
        base.OnCreate(savedInstanceState);

        // La barra de estado, del mismo tono que la app.
        Window?.SetStatusBarColor(Android.Graphics.Color.ParseColor("#10141A"));
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        PdfIntent.Revisar(intent);
    }
}
