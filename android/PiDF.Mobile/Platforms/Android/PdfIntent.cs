using Android.Content;

namespace PiDF.Mobile;

/// <summary>
/// Recoge el PDF con el que abren la app desde otra aplicación (Archivos, Correo,
/// WhatsApp…). Se guarda aquí y la pantalla de inicio lo abre en cuanto aparece.
/// </summary>
public static class PdfIntent
{
    // Es el nombre de columna de OpenableColumns, que en las bibliotecas nuevas
    // quedó obsoleto: la cadena no cambia nunca.
    private const string ColumnaNombre = "_display_name";

    private static string? _nombre;
    private static byte[]? _contenido;

    public static void Revisar(Intent? intent)
    {
        if (intent is null)
        {
            return;
        }

        var ver = intent.Action == Intent.ActionView;
        if (!ver && intent.Action != Intent.ActionSend)
        {
            return;
        }

        Android.Net.Uri? uri = ver ? intent.Data : null;
        if (uri is null && intent.GetParcelableExtra(Intent.ExtraStream) is Android.Net.Uri compartido)
        {
            uri = compartido;
        }

        if (uri is null)
        {
            return;
        }

        try
        {
            var contexto = Android.App.Application.Context;
            using var entrada = contexto.ContentResolver?.OpenInputStream(uri);
            if (entrada is null)
            {
                return;
            }

            using var memoria = new MemoryStream();
            entrada.CopyTo(memoria);

            _contenido = memoria.ToArray();
            _nombre = Nombre(contexto, uri) ?? "documento.pdf";
        }
        catch (Exception exception)
        {
            Android.Util.Log.Error("PiDF", $"No se pudo leer el PDF recibido: {exception}");
        }
    }

    /// <summary>Devuelve el PDF pendiente y lo olvida, para no abrirlo dos veces.</summary>
    public static (string? Nombre, byte[]? Contenido) TomarPendiente()
    {
        var resultado = (_nombre, _contenido);
        _nombre = null;
        _contenido = null;
        return resultado;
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
