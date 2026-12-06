using Android.Content;

namespace PiDF.Mobile;

/// <summary>
/// Lee el PDF con el que abren la app desde otra aplicación (Archivos, Correo,
/// WhatsApp…). La lectura va fuera del hilo de la ventana, que a esas alturas
/// todavía se está montando.
/// </summary>
public static class PdfIntent
{
    // Es el nombre de columna de OpenableColumns, que en las bibliotecas nuevas
    // quedó obsoleto: la cadena no cambia nunca.
    private const string ColumnaNombre = "_display_name";

    /// <summary>Lee el PDF que trae el intent, si trae alguno.</summary>
    public static async Task<(string? Nombre, byte[]? Contenido, bool Compartido)> LeerAsync(Intent? intent)
    {
        UltimoError = null;

        var uri = Direccion(intent);
        if (uri is null)
        {
            return (null, null, false);
        }

        var compartido = intent?.Action == Intent.ActionSend;
        var (nombre, contenido) = await Task.Run(() => Leer(uri));

        return (nombre, contenido, compartido);
    }

    /// <summary>Qué falló la última vez que se intentó leer un PDF recibido.</summary>
    public static string? UltimoError { get; private set; }

    private static Android.Net.Uri? Direccion(Intent? intent)
    {
        if (intent is null)
        {
            return null;
        }

        var ver = intent.Action == Intent.ActionView;
        if (!ver && intent.Action != Intent.ActionSend)
        {
            return null;
        }

        Android.Net.Uri? uri = ver ? intent.Data : null;

        if (uri is null && intent.GetParcelableExtra(Intent.ExtraStream) is Android.Net.Uri compartido)
        {
            uri = compartido;
        }

        // Muchas apps mandan el archivo en el ClipData, que es lo que lleva pegado
        // el permiso de lectura.
        if (uri is null && intent.ClipData is { ItemCount: > 0 } datos)
        {
            uri = datos.GetItemAt(0)?.Uri;
        }

        Android.Util.Log.Info("PiDF", $"Intento {intent.Action}: {(uri is null ? "sin PDF" : "con PDF")}");

        return uri;
    }

    private static (string? Nombre, byte[]? Contenido) Leer(Android.Net.Uri uri)
    {
        try
        {
            var contexto = Android.App.Application.Context;
            using var entrada = contexto.ContentResolver?.OpenInputStream(uri);
            if (entrada is null)
            {
                return (null, null);
            }

            using var memoria = new MemoryStream();
            entrada.CopyTo(memoria);

            return (Nombre(contexto, uri) ?? "documento.pdf", memoria.ToArray());
        }
        catch (Exception exception)
        {
            UltimoError = "No se pudo leer el archivo. Prueba a compartirlo otra vez desde la app de origen.";
            Android.Util.Log.Error("PiDF", $"No se pudo leer el PDF recibido: {exception}");
            return (null, null);
        }
    }

    private static string? Nombre(Context contexto, Android.Net.Uri uri)
    {
        if (uri.Scheme == "file")
        {
            return uri.LastPathSegment;
        }

        try
        {
            using var cursor = contexto.ContentResolver?.Query(uri, [ColumnaNombre], null, null, null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                var indice = cursor.GetColumnIndex(ColumnaNombre);
                if (indice >= 0)
                {
                    return cursor.GetString(indice);
                }
            }
        }
        catch (Exception)
        {
            // Sin nombre se usa el genérico; no vale la pena molestar por esto.
        }

        return null;
    }
}
