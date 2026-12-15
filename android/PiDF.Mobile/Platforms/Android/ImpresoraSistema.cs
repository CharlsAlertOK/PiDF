using Android.Content;
using Android.OS;
using Android.Print;
using Java.IO;

namespace PiDF.Mobile;

/// <summary>
/// Impresión en las impresoras del propio teléfono con el diálogo de Android:
/// los servicios de impresión instalados (Wi-Fi, USB/OTG, Mopria, apps del
/// fabricante) y «Guardar como PDF». No necesita cuenta ni el PC encendido.
/// </summary>
public static class ImpresoraSistema
{
    /// <summary>
    /// Abre el diálogo de impresión de Android con el PDF indicado. Devuelve false
    /// si no hay ventana donde mostrarlo o si el teléfono no trae marco de impresión.
    /// </summary>
    public static bool Imprimir(string nombre, byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);

        var actividad = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
        if (actividad is null)
        {
            return false;
        }

        if (actividad.GetSystemService(Context.PrintService) is not PrintManager gestor)
        {
            return false;
        }

        var titulo = Path.GetFileNameWithoutExtension(nombre);
        if (string.IsNullOrWhiteSpace(titulo))
        {
            titulo = "documento";
        }

        var atributos = new PrintAttributes.Builder()
            .SetColorMode(PrintColorMode.Color)
            .Build();

        gestor.Print(titulo, new AdaptadorPdf(titulo + ".pdf", contenido), atributos);
        return true;
    }

    /// <summary>
    /// Sirve el PDF tal cual al servicio de impresión que elija el usuario en el
    /// diálogo. El sistema y el servicio se encargan de dibujarlo en la impresora.
    /// </summary>
    private sealed class AdaptadorPdf(string nombreArchivo, byte[] contenido) : PrintDocumentAdapter
    {
        public override void OnLayout(
            PrintAttributes? oldAttributes,
            PrintAttributes? newAttributes,
            CancellationSignal? cancellationSignal,
            LayoutResultCallback? callback,
            Bundle? extras)
        {
            if (cancellationSignal?.IsCanceled == true)
            {
                callback?.OnLayoutCancelled();
                return;
            }

            var info = new PrintDocumentInfo.Builder(nombreArchivo)
                .SetContentType(PrintContentType.Document)
                .Build();

            callback?.OnLayoutFinished(info, true);
        }

        public override void OnWrite(
            PageRange[]? pages,
            ParcelFileDescriptor? destination,
            CancellationSignal? cancellationSignal,
            WriteResultCallback? callback)
        {
            if (cancellationSignal?.IsCanceled == true || destination?.FileDescriptor is null)
            {
                callback?.OnWriteCancelled();
                return;
            }

            try
            {
                using (var salida = new FileOutputStream(destination!.FileDescriptor!))
                {
                    salida.Write(contenido);
                    salida.Flush();
                }

                callback?.OnWriteFinished([PageRange.AllPages!]);
            }
            catch (Exception exception)
            {
                callback?.OnWriteFailed(exception.Message);
            }
        }
    }
}
