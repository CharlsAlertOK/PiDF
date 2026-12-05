using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using Microsoft.Win32;
using PiDF.PdfWrite;

namespace PiDF.App.Views;

/// <summary>Pide el certificado y la contraseña con los que se va a firmar el documento.</summary>
public partial class CertificateDialog : Window
{
    private X509Certificate2? _certificate;

    public CertificateDialog()
    {
        InitializeComponent();

        Loaded += (_, _) => CertificatePathInput.Focus();
        Closed += (_, _) =>
        {
            if (!_entregado)
            {
                _certificate?.Dispose();
                _certificate = null;
            }
        };

        PasswordInput.PasswordChanged += (_, _) => TryLoad();
        CertificatePathInput.TextChanged += (_, _) => TryLoad();
    }

    private bool _entregado;

    /// <summary>Certificado cargado, con su clave privada. Lo libera quien lo pide.</summary>
    public X509Certificate2? Certificate => _certificate;

    public string? Reason =>
        string.IsNullOrWhiteSpace(ReasonInput.Text) ? null : ReasonInput.Text.Trim();

    public string? Location =>
        string.IsNullOrWhiteSpace(LocationInput.Text) ? null : LocationInput.Text.Trim();

    /// <summary>Abre el diálogo con un archivo ya elegido.</summary>
    public void SetCertificatePath(string path)
    {
        CertificatePathInput.Text = path;
        TryLoad();
        PasswordInput.Focus();
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Elegir certificado",
            Filter = "Certificado con clave privada (*.pfx;*.p12)|*.pfx;*.p12|Todos los archivos (*.*)|*.*",
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            CertificatePathInput.Text = dialog.FileName;
            PasswordInput.Focus();
        }
    }

    private void TryLoad()
    {
        _certificate?.Dispose();
        _certificate = null;
        SignButton.IsEnabled = false;

        var path = CertificatePathInput.Text;
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusText.Text = "Elige el archivo del certificado.";
            return;
        }

        try
        {
            var certificate = PdfDigitalSigner.LoadCertificate(path, PasswordInput.Password);
            _certificate = certificate;

            var caduca = certificate.NotAfter.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var vencido = certificate.NotAfter < DateTime.Now;
            StatusText.Text = vencido
                ? $"«{PdfDigitalSigner.GetHolderName(certificate)}» caducó el {caduca}."
                : $"Firmará «{PdfDigitalSigner.GetHolderName(certificate)}», válido hasta el {caduca}.";
            SignButton.IsEnabled = !vencido;
        }
        catch (InvalidOperationException exception)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (_certificate is null)
        {
            StatusText.Text = "Todavía no hay un certificado válido cargado.";
            return;
        }

        _entregado = true;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
