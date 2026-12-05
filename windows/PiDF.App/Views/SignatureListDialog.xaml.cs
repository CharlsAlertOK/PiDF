using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PiDF.PdfWrite;

namespace PiDF.App.Views;

/// <summary>Enseña qué firmas lleva el documento y si siguen siendo válidas.</summary>
public partial class SignatureListDialog : Window
{
    public SignatureListDialog(IReadOnlyList<PdfSignatureInfo> signatures)
    {
        InitializeComponent();

        var validas = signatures.Count(s => s.IsCryptographicallyValid && !s.DocumentChangedAfterSigning);
        var tocadas = signatures.Count(s => s.DocumentChangedAfterSigning);
        var rotas = signatures.Count(s => !s.IsCryptographicallyValid);

        SummaryText.Text = signatures.Count switch
        {
            0 => "Este documento no lleva ninguna firma digital. Cualquiera puede haberlo modificado.",
            _ => $"{signatures.Count} firma(s): {validas} correcta(s), {tocadas} con cambios posteriores y {rotas} que no cuadran.",
        };

        SignatureList.ItemsSource = signatures.Select(ToRow).ToList();
    }

    private static SignatureRow ToRow(PdfSignatureInfo firma)
    {
        var color = firma switch
        {
            { IsCryptographicallyValid: false } => Color.FromRgb(0xC4, 0x2B, 0x1C),
            { DocumentChangedAfterSigning: true } => Color.FromRgb(0xE0, 0x8A, 0x00),
            { IsTrusted: true } => Color.FromRgb(0x0F, 0x7B, 0x3F),
            _ => Color.FromRgb(0x5A, 0x5A, 0x5A),
        };

        var cuando = firma.SignedAt is { } fecha
            ? $"Firmado el {fecha.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}"
            : "Sin fecha en la firma";

        var detalles = new List<string>();
        if (!string.IsNullOrWhiteSpace(firma.Reason))
        {
            detalles.Add($"Motivo: {firma.Reason}");
        }

        if (!string.IsNullOrWhiteSpace(firma.Location))
        {
            detalles.Add($"Lugar: {firma.Location}");
        }

        if (firma.HasTimeStamp)
        {
            detalles.Add("Con sello de tiempo");
        }

        var certificado = new List<string>();
        if (!string.IsNullOrWhiteSpace(firma.Issuer))
        {
            certificado.Add($"Emitido por {firma.Issuer}");
        }

        if (firma.CertificateValidUntil is { } caduca)
        {
            certificado.Add($"válido hasta {caduca.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}");
        }

        if (!firma.IsTrusted)
        {
            certificado.Add("certificado no reconocido por Windows");
        }

        return new SignatureRow(
            string.IsNullOrWhiteSpace(firma.Holder) ? "Firmante desconocido" : firma.Holder,
            cuando,
            detalles.Count > 0 ? string.Join(" · ", detalles) : "Sin motivo indicado",
            certificado.Count > 0 ? string.Join(" · ", certificado) : string.Empty,
            firma.Summary,
            new SolidColorBrush(color));
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>Lo que se pinta de cada firma.</summary>
    private sealed record SignatureRow(
        string Holder,
        string When,
        string Detail,
        string Certificate,
        string StatusText,
        Brush StatusBrush);
}
