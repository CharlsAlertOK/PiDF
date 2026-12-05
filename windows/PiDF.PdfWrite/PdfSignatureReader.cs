using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace PiDF.PdfWrite;

/// <summary>Una firma encontrada dentro de un PDF, con lo que se puede comprobar de ella.</summary>
public sealed record PdfSignatureInfo
{
    /// <summary>Nombre del campo de firma, si el archivo lo guarda.</summary>
    public string? FieldName { get; init; }

    /// <summary>Titular del certificado que firmó.</summary>
    public string Holder { get; init; } = string.Empty;

    /// <summary>Quién emitió el certificado.</summary>
    public string Issuer { get; init; } = string.Empty;

    public DateTimeOffset? SignedAt { get; init; }

    public DateTimeOffset? CertificateValidUntil { get; init; }

    public string? Reason { get; init; }

    public string? Location { get; init; }

    /// <summary>La firma criptográfica cuadra con el contenido del archivo.</summary>
    public bool IsCryptographicallyValid { get; init; }

    /// <summary>La firma cubre todo el archivo menos su propio hueco.</summary>
    public bool CoversWholeFile { get; init; }

    /// <summary>El documento se tocó después de firmar (la firma ya no protege nada).</summary>
    public bool DocumentChangedAfterSigning => IsCryptographicallyValid && !CoversWholeFile;

    /// <summary>La cadena de certificados es de confianza en este equipo.</summary>
    public bool IsTrusted { get; init; }

    /// <summary>Lleva sello de tiempo (atributo RFC 3161).</summary>
    public bool HasTimeStamp { get; init; }

    /// <summary>Qué se le puede decir al usuario, en una línea.</summary>
    public string Summary
    {
        get
        {
            if (!IsCryptographicallyValid)
            {
                return "La firma no cuadra: el archivo no es el que se firmó.";
            }

            if (DocumentChangedAfterSigning)
            {
                return "Válida, pero el documento cambió después de firmar.";
            }

            return IsTrusted
                ? "Válida y con certificado de confianza."
                : "Válida, con certificado propio (no está en la lista de confianza de Windows).";
        }
    }
}

/// <summary>
/// Lee las firmas de un PDF y comprueba si siguen siendo válidas. No se fía del dibujo que se ve
/// en la página: recalcula el resumen de lo que cubre cada firma y lo compara con el certificado.
/// </summary>
public static class PdfSignatureReader
{
    private static readonly Regex ByteRangePattern = new(
        @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]",
        RegexOptions.CultureInvariant);

    private static readonly Regex ContentsPattern = new(
        @"/Contents\s*<([0-9A-Fa-f\s]+)>",
        RegexOptions.CultureInvariant);

    private static readonly Regex DatePattern = new(
        @"/(?:M|SignDate)\s*\(D:(\d{4})(\d{2})?(\d{2})?(\d{2})?(\d{2})?(\d{2})?",
        RegexOptions.CultureInvariant);

    private static readonly Regex ReasonPattern = new(
        @"/Reason\s*\(([^)]*)\)",
        RegexOptions.CultureInvariant);

    private static readonly Regex LocationPattern = new(
        @"/Location\s*\(([^)]*)\)",
        RegexOptions.CultureInvariant);

    private static readonly Regex FieldNamePattern = new(
        @"/T\s*\(([^)]*)\)",
        RegexOptions.CultureInvariant);

    /// <summary>Devuelve todas las firmas que lleva el documento, en el orden en que están.</summary>
    public static IReadOnlyList<PdfSignatureInfo> Read(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        var text = Encoding.Latin1.GetString(pdf);
        var firmas = new List<PdfSignatureInfo>();

        foreach (Match match in ByteRangePattern.Matches(text))
        {
            var numeros = match.Groups.Cast<Group>().Skip(1)
                .Select(g => long.Parse(g.Value, CultureInfo.InvariantCulture))
                .ToArray();

            var info = Verificar(pdf, text, match, numeros);
            if (info is not null)
            {
                firmas.Add(info);
            }
        }

        return firmas;
    }

    private static PdfSignatureInfo? Verificar(byte[] pdf, string text, Match byteRange, long[] numeros)
    {
        // El hueco del certificado está entre los dos rangos y empieza por «<».
        var inicioHueco = (int)numeros[1];
        var finHueco = (int)numeros[2];

        if (inicioHueco <= 0 || finHueco <= inicioHueco || finHueco > pdf.Length)
        {
            return null;
        }

        var trozo = text[Math.Max(0, inicioHueco - 4096)..finHueco];
        var contents = ContentsPattern.Matches(trozo).Cast<Match>().LastOrDefault();
        if (contents is null)
        {
            return null;
        }

        byte[] firma;
        try
        {
            firma = Convert.FromHexString(contents.Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal));
        }
        catch (FormatException)
        {
            return null;
        }

        if (firma.Length < 8)
        {
            return null;
        }

        // El CMS puede venir con relleno de ceros detrás: se recorta a su longitud real.
        var der = firma[..Math.Min(firma.Length, TamanoDer(firma))];

        var contenido = new byte[numeros[1] + numeros[3]];
        Array.Copy(pdf, numeros[0], contenido, 0, numeros[1]);
        Array.Copy(pdf, numeros[2], contenido, numeros[1], numeros[3]);

        var valida = false;
        var confiable = false;
        string titular = string.Empty;
        string emisor = string.Empty;
        DateTimeOffset? caduca = null;
        var selloDeTiempo = false;

        try
        {
            var cms = new SignedCms(new ContentInfo(contenido), detached: true);
            cms.Decode(der);

            // Sin la cadena de confianza: un certificado propio también debe cuadrar.
            cms.CheckSignature(verifySignatureOnly: true);
            valida = true;

            var firmante = cms.SignerInfos.Cast<SignerInfo>().FirstOrDefault();
            if (firmante?.Certificate is { } certificado)
            {
                titular = certificado.GetNameInfo(X509NameType.SimpleName, forIssuer: false) ?? certificado.Subject;
                emisor = certificado.GetNameInfo(X509NameType.SimpleName, forIssuer: true) ?? certificado.Issuer;
                caduca = new DateTimeOffset(certificado.NotAfter.ToUniversalTime(), TimeSpan.Zero);

                using var cadena = new X509Chain();
                cadena.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                cadena.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
                confiable = cadena.Build(certificado);
            }

            selloDeTiempo = firmante?.UnsignedAttributes?
                .Cast<CryptographicAttributeObject>()
                .Any(a => a.Oid.Value == "1.2.840.113549.1.9.16.2.14") == true;

            // La cadena puede ser válida aunque no sea de confianza; se intenta por separado.
            if (!confiable && firmante?.Certificate is { } otro)
            {
                using var cadena2 = new X509Chain();
                cadena2.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
                cadena2.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
                confiable = cadena2.Build(otro) && EsDeConfianza(otro);
            }
        }
        catch (CryptographicException)
        {
            valida = false;
        }

        var contexto = text[Math.Max(0, byteRange.Index - 2048)..Math.Min(text.Length, byteRange.Index + 2048)];

        return new PdfSignatureInfo
        {
            FieldName = Leer(FieldNamePattern, contexto),
            Holder = titular,
            Issuer = emisor,
            SignedAt = LeerFecha(contexto),
            CertificateValidUntil = caduca,
            Reason = Leer(ReasonPattern, contexto),
            Location = Leer(LocationPattern, contexto),
            IsCryptographicallyValid = valida,
            CoversWholeFile = CubreTodoElArchivo(numeros, pdf.Length),
            IsTrusted = confiable,
            HasTimeStamp = selloDeTiempo,
        };
    }

    /// <summary>¿Los dos rangos dejan fuera solo el hueco de la firma?</summary>
    private static bool CubreTodoElArchivo(long[] numeros, int longitud)
    {
        var segundoFinal = numeros[2] + numeros[3];
        var hueco = numeros[2] - (numeros[0] + numeros[1]);
        return numeros[0] == 0 && segundoFinal == longitud && hueco > 2 && hueco < 40000;
    }

    private static bool EsDeConfianza(X509Certificate2 certificado)
    {
        using var cadena = new X509Chain();
        cadena.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return cadena.Build(certificado);
    }

    private static string? Leer(Regex patron, string texto)
    {
        var coincidencia = patron.Match(texto);
        return coincidencia.Success ? coincidencia.Groups[1].Value.Trim() : null;
    }

    private static DateTimeOffset? LeerFecha(string texto)
    {
        var coincidencia = DatePattern.Match(texto);
        if (!coincidencia.Success)
        {
            return null;
        }

        var valores = coincidencia.Groups.Cast<Group>().Skip(1)
            .Select(g => g.Success && int.TryParse(g.Value, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .ToArray();

        try
        {
            return new DateTimeOffset(
                valores[0],
                Math.Max(1, valores[1]),
                Math.Max(1, valores[2]),
                Math.Min(23, valores[3]),
                Math.Min(59, valores[4]),
                Math.Min(59, valores[5]),
                TimeSpan.Zero);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Longitud real de la estructura ASN.1, sin el relleno de ceros que añade el PDF.</summary>
    private static int TamanoDer(byte[] datos)
    {
        if (datos.Length < 3 || datos[0] != 0x30)
        {
            return 0;
        }

        var primero = datos[1];
        if (primero < 0x80)
        {
            return 2 + primero;
        }

        var cuenta = primero & 0x7F;
        if (cuenta > 4 || datos.Length < 2 + cuenta)
        {
            return 0;
        }

        var longitud = 0;
        for (var i = 0; i < cuenta; i++)
        {
            longitud = (longitud << 8) | datos[2 + i];
        }

        var total = 2 + cuenta + longitud;
        return total > 0 && total <= datos.Length ? total : 0;
    }
}
