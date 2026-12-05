using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PiDF.PdfWrite;

/// <summary>
/// Añade enlaces dentro de un PDF existente. PDFium puede leer los enlaces pero no
/// crearlos, así que el objeto se escribe a mano: la anotación <c>/Link</c> con su
/// acción <c>/URI</c>, añadida a <c>/Annots</c> de la página.
/// </summary>
public static class PdfLinkBuilder
{
    /// <summary>Tipos de enlace que se aceptan, para no colar <c>javascript:</c> en un PDF.</summary>
    private static readonly string[] Esquemas = ["http://", "https://", "mailto:", "tel:", "file:", "ftp://"];

    /// <summary>
    /// Añade un enlace web a una zona de la página (coordenadas en puntos PDF, origen
    /// abajo a la izquierda) y devuelve el documento resultante.
    /// </summary>
    public static byte[] AddUriLink(
        byte[] pdf,
        int pageIndex,
        double left,
        double bottom,
        double right,
        double top,
        string uri,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrWhiteSpace(uri);

        var destino = uri.Trim();

        if (!Esquemas.Any(esquema => destino.StartsWith(esquema, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                $"Solo se admiten enlaces http, https, mailto, tel, ftp y file. Se recibió «{destino}».",
                nameof(uri));
        }

        var ancho = Math.Abs(right - left);
        var alto = Math.Abs(top - bottom);
        if (ancho < 2 || alto < 2)
        {
            throw new ArgumentException("La zona del enlace es demasiado pequeña.", nameof(left));
        }

        using var entrada = new MemoryStream(pdf, writable: false);
        using var document = PdfImageStamper.Open(entrada, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var page = document.Pages[pageIndex];

        var accion = new PdfDictionary(document);
        accion.Elements.SetName("/S", "/URI");
        accion.Elements.SetString("/URI", destino);
        document.Internals.AddObject(accion);

        var enlace = new PdfDictionary(document);
        enlace.Elements.SetName("/Type", "/Annot");
        enlace.Elements.SetName("/Subtype", "/Link");
        enlace.Elements.SetInteger("/F", 4);
        enlace.Elements.SetRectangle(
            "/Rect",
            new PdfRectangle(new XRect(Math.Min(left, right), Math.Min(bottom, top), ancho, alto)));
        enlace.Elements.SetReference("/P", page);
        enlace.Elements.SetString("/Contents", destino);
        enlace.Elements.SetReference("/A", accion);
        document.Internals.AddObject(enlace);

        var annots = page.Elements.GetArray("/Annots");
        if (annots is null)
        {
            annots = new PdfArray(document);
            page.Elements["/Annots"] = annots;
        }

        annots.Elements.Add(enlace.Reference!);

        return PdfImageStamper.Save(document);
    }
}
