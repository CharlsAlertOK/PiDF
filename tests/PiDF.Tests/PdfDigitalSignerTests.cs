using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using PiDF.Pdfium;
using PiDF.PdfWrite;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Firma digital con certificado: se comprueba que el archivo queda firmado de verdad, no solo
/// que lleve un sello. El resumen firmado se recalcula y se compara con el que guarda el CMS.
/// </summary>
public sealed class PdfDigitalSignerTests
{
    [Fact]
    public void TheSignatureCoversTheWholeFileExceptItsOwnHole()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, "Conformidad", "Panamá");

        var text = Encoding.Latin1.GetString(signed);
        Assert.Matches(@"/Type\s*/Sig", text);
        Assert.Matches(@"/SubFilter\s*/adbe\.pkcs7\.detached", text);

        var signature = ReadSignature(signed);

        // El primer rango empieza en 0 y los dos rangos, con el hueco en medio, cubren el archivo.
        Assert.Equal(0, signature.FirstOffset);
        Assert.Equal(signed.Length, signature.SecondOffset + signature.SecondLength);
        Assert.Equal(signature.FirstLength + 1, signature.HexOffset);
        Assert.Equal(signature.SecondOffset - 1, signature.HexOffset + signature.HexLength);

        // El hueco no está vacío: ahí vive el certificado.
        Assert.True(signature.Hex.TrimEnd('0').Length > 1000, "El hueco de la firma está vacío.");
    }

    [Fact]
    public void TheSignatureVerifiesAgainstTheFileContent()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, "Conformidad", "Panamá");

        var signature = ReadSignature(signed);

        var cms = new SignedCms(new ContentInfo(SignedContent(signed, signature)), detached: true);
        cms.Decode(signature.Der);

        // Si la firma no cubriera exactamente estos bytes, esto lanzaría CryptographicException.
        cms.CheckSignature(verifySignatureOnly: true);

        var signer = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        Assert.NotNull(signer.Certificate);
    }

    [Fact]
    public void TouchingTheFileAfterSigningBreaksTheSignature()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, "Conformidad", "Panamá");

        var signature = ReadSignature(signed);

        // Un solo byte cambiado en la parte cubierta, fuera del hueco del certificado.
        var manipulado = (byte[])signed.Clone();
        manipulado[200] = (byte)(manipulado[200] == (byte)'x' ? (byte)'y' : (byte)'x');

        var cms = new SignedCms(new ContentInfo(SignedContent(manipulado, signature)), detached: true);
        cms.Decode(signature.Der);

        Assert.ThrowsAny<CryptographicException>(() => cms.CheckSignature(verifySignatureOnly: true));
    }

    [Fact]
    public void TheCertificateInTheSignatureIsTheOneWeUsed()
    {
        using var certificate = CreateCertificate("Carlos Pérez");

        var signed = Sign(MinimalPdfFactory.BlankPage(), "Recibí", null, certificate);

        var signature = ReadSignature(signed);

        var cms = new SignedCms();
        cms.Decode(signature.Der);

        var signer = Assert.Single(cms.SignerInfos.Cast<SignerInfo>());
        Assert.Equal(certificate.Thumbprint, signer.Certificate?.Thumbprint);
        Assert.Equal("Carlos Pérez", PdfDigitalSigner.GetHolderName(certificate));
    }

    [Fact]
    public void TheSignedDocumentStillOpensAndKeepsItsText()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, null, null);

        using var documento = PdfiumDocument.Load(signed);
        Assert.Equal(1, documento.PageCount);
        Assert.Contains("Contrato", documento.GetTextLayout(0).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ASignatureWithoutPrivateKeyIsRefused()
    {
        using var certificate = CreateCertificate("Sin clave");

        var path = Path.Combine(Path.GetTempPath(), $"pidf-cert-{Guid.NewGuid():N}.cer");
        try
        {
            File.WriteAllBytes(path, certificate.Export(X509ContentType.Cert));
            var error = Assert.Throws<InvalidOperationException>(() => PdfDigitalSigner.LoadCertificate(path, null));
            Assert.Contains("clave privada", error.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ACertificateOpensWithItsPassword()
    {
        using var certificate = CreateCertificate("Carlos Pérez");

        var path = Path.Combine(Path.GetTempPath(), $"pidf-cert-{Guid.NewGuid():N}.pfx");
        try
        {
            File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, "secreta"));

            using var loaded = PdfDigitalSigner.LoadCertificate(path, "secreta");
            Assert.Equal(certificate.Thumbprint, loaded.Thumbprint);
            Assert.True(loaded.HasPrivateKey);

            Assert.Throws<InvalidOperationException>(() => PdfDigitalSigner.LoadCertificate(path, "otra"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void AnAreaTooSmallIsRefused()
    {
        using var certificate = CreateCertificate("Carlos Pérez");

        Assert.Throws<InvalidOperationException>(() => PdfDigitalSigner.Sign(
            MinimalPdfFactory.BlankPage(),
            certificate,
            0,
            new PdfSignRectangle(10, 10, 10, 5)));
    }

    [Fact]
    public void ANewSignatureIsReadBackAsValid()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, "Conformidad", "Panamá");

        var firma = Assert.Single(PdfSignatureReader.Read(signed));

        Assert.True(firma.IsCryptographicallyValid, firma.Summary);
        Assert.True(firma.CoversWholeFile);
        Assert.False(firma.DocumentChangedAfterSigning);
        Assert.Equal("Carlos Pérez", firma.Holder);
        Assert.Equal("Conformidad", firma.Reason);
        Assert.Equal("Panamá", firma.Location);
        Assert.Contains("Válida", firma.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADocumentChangedAfterSigningIsDetected()
    {
        var original = MinimalPdfFactory.TextDocument("Contrato de servicios");

        var signed = Sign(original, "Conformidad", "Panamá");

        // Se toca un byte de la parte cubierta, como haría cualquiera al editarlo.
        var tocado = (byte[])signed.Clone();
        tocado[200] = (byte)(tocado[200] == (byte)'x' ? (byte)'y' : (byte)'x');

        var firma = Assert.Single(PdfSignatureReader.Read(tocado));

        Assert.False(firma.IsCryptographicallyValid);
        Assert.Contains("no cuadra", firma.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ADocumentWithNoSignaturesReturnsNothing()
    {
        Assert.Empty(PdfSignatureReader.Read(MinimalPdfFactory.BlankPage()));
    }

    [Fact]
    public void TheSignatureAppearsInThePaidReportsAsOwnCertificate()
    {
        var signed = Sign(MinimalPdfFactory.BlankPage(), "Recibí", null);

        var firma = Assert.Single(PdfSignatureReader.Read(signed));

        // El certificado de prueba es propio: válido pero no de confianza.
        Assert.False(firma.IsTrusted);
        Assert.False(firma.HasTimeStamp);
        Assert.NotNull(firma.CertificateValidUntil);
    }

    // --- Ayudas ----------------------------------------------------------------

    /// <summary>El contenido que de verdad firma el archivo: los dos rangos, sin el hueco.</summary>
    private static byte[] SignedContent(byte[] pdf, SignatureLayout signature)
    {
        var content = new byte[signature.FirstLength + signature.SecondLength];
        Array.Copy(pdf, signature.FirstOffset, content, 0, signature.FirstLength);
        Array.Copy(pdf, signature.SecondOffset, content, signature.FirstLength, signature.SecondLength);
        return content;
    }

    private static byte[] Sign(byte[] pdf, string? reason, string? location, X509Certificate2? certificate = null)    {
        var details = new PdfSignatureDetails { Reason = reason, Location = location, ContactInfo = "carlos@ejemplo.com" };
        var area = new PdfSignRectangle(72, 640, 220, 70);

        if (certificate is not null)
        {
            return PdfDigitalSigner.Sign(pdf, certificate, 0, area, details);
        }

        using var propia = CreateCertificate("Carlos Pérez");
        return PdfDigitalSigner.Sign(pdf, propia, 0, area, details);
    }

    private static X509Certificate2 CreateCertificate(string holder)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={holder}, O=PiDF",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));

        return request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(1));
    }

    /// <summary>Las cuatro cifras de la firma y el certificado tal y como quedaron en el archivo.</summary>
    private sealed record SignatureLayout(
        int FirstOffset,
        int FirstLength,
        int SecondOffset,
        int SecondLength,
        int HexOffset,
        int HexLength,
        string Hex,
        byte[] Der);

    private static SignatureLayout ReadSignature(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);

        var match = Regex.Match(text, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        Assert.True(match.Success, "No se encontró /ByteRange en la firma.");

        var numbers = match.Groups.Cast<Group>().Skip(1)
            .Select(g => long.Parse(g.Value, CultureInfo.InvariantCulture))
            .Select(n => (int)n)
            .ToArray();

        // Entre los dos rangos queda «<hex>»: un byte para el < y otro para el >.
        var hexOffset = numbers[1] + 1;
        var hexLength = numbers[2] - hexOffset - 1;
        Assert.True(hexLength > 0, "La firma no reservó hueco para el certificado.");
        Assert.Equal('<', text[numbers[1]]);
        Assert.Equal('>', text[numbers[2] - 1]);

        var hex = text.Substring(hexOffset, hexLength);
        var raw = Convert.FromHexString(hex);

        return new SignatureLayout(
            numbers[0],
            numbers[1],
            numbers[2],
            numbers[3],
            hexOffset,
            hexLength,
            hex,
            raw[..DerLength(raw)]);
    }

    /// <summary>Cuánto ocupa de verdad la estructura ASN.1, sin contar el relleno de ceros.</summary>
    private static int DerLength(byte[] data)
    {
        Assert.True(data.Length > 2, "El hueco de la firma es demasiado pequeño.");
        Assert.Equal(0x30, data[0]);

        var first = data[1];
        if (first < 0x80)
        {
            return 2 + first;
        }

        var count = first & 0x7F;
        var length = 0;
        for (var index = 0; index < count; index++)
        {
            length = (length << 8) | data[2 + index];
        }

        return 2 + count + length;
    }
}
