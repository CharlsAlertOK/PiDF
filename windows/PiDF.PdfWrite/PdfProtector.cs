using PdfSharp.Pdf.IO;

namespace PiDF.PdfWrite;

/// <summary>Qué puede hacer quien abra el documento sin la contraseña del propietario.</summary>
public sealed record PdfPermissions
{
    /// <summary>Todos los permisos concedidos (por defecto).</summary>
    public static PdfPermissions All { get; } = new();

    /// <summary>Solo lectura: no se puede imprimir ni modificar.</summary>
    public static PdfPermissions ReadOnly { get; } = new()
    {
        Print = false,
        Modify = false,
        Copy = false,
        Annotate = false,
        FillForms = false,
        Assemble = false,
        PrintHighQuality = false,
    };

    public bool Print { get; init; } = true;

    public bool Modify { get; init; } = true;

    public bool Copy { get; init; } = true;

    public bool Annotate { get; init; } = true;

    public bool FillForms { get; init; } = true;

    public bool Assemble { get; init; } = true;

    /// <summary>Imprimir en alta calidad (si <see cref="Print"/> está a <c>false</c>, da igual).</summary>
    public bool PrintHighQuality { get; init; } = true;
}

/// <summary>
/// Cifra un PDF con contraseña de apertura y permisos.
/// </summary>
/// <remarks>
/// Usa <b>AES-256</b> (revisión 6 del estándar de seguridad de PDF), que es lo que piden las
/// versiones actuales de Adobe, Edge y Foxit. Lo hace PDFsharp: PDFium no expone el cifrado al
/// guardar. El archivo resultante pide la contraseña al abrirlo y no deja hacer lo que no
/// permitas con la contraseña del propietario.
/// </remarks>
public static class PdfProtector
{
    /// <summary>
    /// Cifra el documento. La contraseña de apertura es obligatoria; la del propietario es la
    /// que permite cambiar los permisos y se puede dejar vacía (se genera una aleatoria).
    /// </summary>
    public static byte[] Protect(
        byte[] pdf,
        string userPassword,
        string? ownerPassword,
        PdfPermissions? permissions = null,
        string? currentPassword = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrWhiteSpace(userPassword);

        permissions ??= PdfPermissions.All;

        using var entrada = new MemoryStream(pdf, writable: false);
        using var document = PdfImageStamper.Open(entrada, currentPassword);

        var security = document.SecuritySettings;
        security.UserPassword = userPassword;
        security.OwnerPassword = string.IsNullOrWhiteSpace(ownerPassword)
            ? Guid.NewGuid().ToString("N")
            : ownerPassword;

        security.PermitPrint = permissions.Print;
        security.PermitModifyDocument = permissions.Modify;
        security.PermitExtractContent = permissions.Copy;
        security.PermitAnnotations = permissions.Annotate;
        security.PermitFormsFill = permissions.FillForms;
        security.PermitAssembleDocument = permissions.Assemble;
        security.PermitFullQualityPrint = permissions.PrintHighQuality;

        document.SecurityHandler.SetEncryptionToV5(true);

        return PdfImageStamper.Save(document);
    }

    /// <summary>
    /// Quita la contraseña y el cifrado de un documento ya abierto. Hace falta la contraseña
    /// de propietario o, si no la hay, la de apertura.
    /// </summary>
    public static byte[] RemoveProtection(byte[] pdf, string password)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        using var entrada = new MemoryStream(pdf, writable: false);
        using var document = PdfImageStamper.Open(entrada, password);

        document.SecurityHandler.SetEncryptionToNoneAndResetPasswords();

        return PdfImageStamper.Save(document);
    }

    /// <summary>Indica si el archivo está cifrado, leyendo su diccionario /Encrypt.</summary>
    public static bool IsProtected(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        // Basta con buscar el nombre /Encrypt: si está cifrado, el trailer lo referencia.
        var texto = System.Text.Encoding.Latin1.GetString(pdf);
        return texto.Contains("/Encrypt", StringComparison.Ordinal);
    }
}
