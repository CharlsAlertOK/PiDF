using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace PiDF.PdfWrite;

/// <summary>Dónde va la firma dentro de la página, en puntos y con el origen arriba a la izquierda.</summary>
public readonly record struct PdfSignRectangle(double X, double Y, double Width, double Height);

/// <summary>Datos que se guardan en el diccionario de firma y se ven en el panel del lector.</summary>
public sealed record PdfSignatureDetails
{
    /// <summary>Por qué se firma («Conformidad», «Recibí», …).</summary>
    public string? Reason { get; init; }

    /// <summary>Dónde se firmó.</summary>
    public string? Location { get; init; }

    /// <summary>Contacto del firmante.</summary>
    public string? ContactInfo { get; init; }

    /// <summary>
    /// Servidor de sello de tiempo RFC 3161. Con él, la firma sigue valiendo aunque el
    /// certificado caduque mañana: queda probado cuándo se firmó.
    /// </summary>
    public string? TimestampUrl { get; init; }
}

/// <summary>
/// Pone una firma digital PKCS#7 en un PDF ya guardado, con el certificado que elija el usuario.
/// </summary>
/// <remarks>
/// La firma cubre todo el archivo menos el hueco del certificado, así que cualquier cambio
/// posterior (aunque sea añadir una anotación) la invalida. Es lo último que se hace.
/// </remarks>
public static class PdfDigitalSigner
{
    /// <summary>
    /// Carga un certificado desde un archivo PKCS#12 (<c>.pfx</c> o <c>.p12</c>).
    /// </summary>
    /// <exception cref="InvalidOperationException">El archivo no abre o no tiene clave privada.</exception>
    public static X509Certificate2 LoadCertificate(string path, string? password)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"No se encuentra el archivo «{Path.GetFileName(path)}».");
        }

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12(
                File.ReadAllBytes(path),
                password,
                X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.Exportable);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "No se ha podido abrir el certificado. Comprueba la contraseña y que sea un archivo .pfx o .p12 con su clave privada.",
                ex);
        }

        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            throw new InvalidOperationException("Ese certificado no incluye la clave privada, así que no puede firmar.");
        }

        return certificate;
    }

    /// <summary>Nombre del titular que se muestra en la interfaz.</summary>
    public static string GetHolderName(X509Certificate2 certificate)
    {
        var nombre = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        return string.IsNullOrWhiteSpace(nombre) ? certificate.Subject : nombre;
    }

    /// <summary>Firma el PDF y devuelve el archivo resultante.</summary>
    /// <param name="pdf">El documento tal y como está en disco.</param>
    /// <param name="certificate">Certificado con clave privada.</param>
    /// <param name="pageIndex">Página donde se dibuja la apariencia (0-based).</param>
    /// <param name="rectangle">Zona de la firma en puntos, con el origen arriba a la izquierda.</param>
    /// <param name="details">Motivo, lugar y contacto que se guardan con la firma.</param>
    public static byte[] Sign(
        byte[] pdf,
        X509Certificate2 certificate,
        int pageIndex,
        PdfSignRectangle rectangle,
        PdfSignatureDetails? details = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(certificate);

        using var entrada = new MemoryStream(pdf, writable: false);
        using var documento = PdfReader.Open(entrada, PdfDocumentOpenMode.Modify);

        if (pageIndex < 0 || pageIndex >= documento.PageCount)
        {
            throw new InvalidOperationException($"La página {pageIndex + 1} no existe en el documento.");
        }

        if (rectangle.Width < 20 || rectangle.Height < 12)
        {
            throw new InvalidOperationException("La zona de la firma es demasiado pequeña.");
        }

        UseSystemFonts();

        var opciones = new DigitalSignatureOptions
        {
            PageIndex = pageIndex,
            Rectangle = new XRect(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height),
            Reason = details?.Reason ?? string.Empty,
            Location = details?.Location ?? string.Empty,
            ContactInfo = details?.ContactInfo ?? string.Empty,
            AppName = "πDF",
            AppearanceHandler = new SignatureAppearance(
                GetHolderName(certificate),
                details?.Reason,
                DateTimeOffset.Now),
        };

        var firmante = new PdfSharpDefaultSigner(certificate, PdfMessageDigestType.SHA256, LeerSello(details?.TimestampUrl));
        DigitalSignatureHandler.ForDocument(documento, firmante, opciones);

        using var salida = new MemoryStream();
        documento.Save(salida, closeStream: false);
        return salida.ToArray();
    }

    private static bool _fuentesListas;

    /// <summary>Acepta la URL del servidor de sello de tiempo, o nada si no se pidió.</summary>
    private static Uri? LeerSello(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri
            : null;
    }

    /// <summary>PDFsharp necesita saber de dónde saca las fuentes para dibujar la apariencia.</summary>
    private static void UseSystemFonts()
    {
        if (_fuentesListas)
        {
            return;
        }

        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        _fuentesListas = true;
    }

    /// <summary>Aspecto de la firma: lo que se ve en la página, no lo que la hace válida.</summary>
    private sealed class SignatureAppearance(string holder, string? reason, DateTimeOffset moment)
        : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics gfx, XRect rect)
        {
            var fuente = new XFont("Arial", 7.5, XFontStyleEx.Regular);
            var fuenteTitulo = new XFont("Arial", 8.5, XFontStyleEx.Bold);

            gfx.DrawRectangle(XPens.Gray, rect.X, rect.Y, rect.Width, rect.Height);
            gfx.DrawLine(XPens.Gray, rect.X, rect.Y + rect.Height * 0.62, rect.X + rect.Width, rect.Y + rect.Height * 0.62);

            var margen = Math.Max(2, rect.Width * 0.04);
            var ancho = rect.Width - (margen * 2);

            gfx.DrawString(
                "Firmado digitalmente por",
                fuente,
                XBrushes.Gray,
                new XRect(rect.X + margen, rect.Y + margen, ancho, rect.Height * 0.3),
                XStringFormats.TopLeft);

            gfx.DrawString(
                holder,
                fuenteTitulo,
                XBrushes.Black,
                new XRect(rect.X + margen, rect.Y + margen + (rect.Height * 0.16), ancho, rect.Height * 0.3),
                XStringFormats.TopLeft);

            var pie = reason is { Length: > 0 }
                ? $"{moment.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)} · {reason}"
                : moment.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

            gfx.DrawString(
                pie,
                fuente,
                XBrushes.Gray,
                new XRect(rect.X + margen, rect.Y + (rect.Height * 0.66), ancho, rect.Height * 0.3),
                XStringFormats.TopLeft);

            gfx.DrawString(
                "πDF",
                fuente,
                XBrushes.Gray,
                new XRect(rect.X + margen, rect.Y + (rect.Height * 0.66), ancho, rect.Height * 0.3),
                XStringFormats.TopRight);
        }
    }
}
