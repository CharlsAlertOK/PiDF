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

    public string? TimestampUrl =>
        string.IsNullOrWhiteSpace(TimestampInput.Text) ? null : TimestampInput.Text.Trim();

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

        // Si se eligió uno del almacén de Windows, manda ese.
        if (StoreInput.SelectedItem is StoreCertificate elegido)
        {
            Mostrar(elegido.Certificate);
            return;
        }

        var path = CertificatePathInput.Text;
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusText.Text = "Elige el archivo del certificado o busca uno en el almacén de Windows.";
            return;
        }

        try
        {
            Mostrar(PdfDigitalSigner.LoadCertificate(path, PasswordInput.Password));
        }
        catch (InvalidOperationException exception)
        {
            StatusText.Text = exception.Message;
        }
    }

    private void Mostrar(X509Certificate2 certificate)
    {
        _certificate = certificate;

        var caduca = certificate.NotAfter.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var vencido = certificate.NotAfter < DateTime.Now;
        StatusText.Text = vencido
            ? $"«{PdfDigitalSigner.GetHolderName(certificate)}» caducó el {caduca}."
            : $"Firmará «{PdfDigitalSigner.GetHolderName(certificate)}», válido hasta el {caduca}.";
        SignButton.IsEnabled = !vencido;
    }

    private void OnFromStore(object sender, RoutedEventArgs e)
    {
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);

            var certificados = store.Certificates
                .Where(c => c.HasPrivateKey)
                .OrderByDescending(c => c.NotAfter)
                .Select(c => new StoreCertificate(c))
                .ToList();

            if (certificados.Count == 0)
            {
                StatusText.Text = "No hay certificados con clave privada en tu almacén de Windows.";
                return;
            }

            StoreInput.ItemsSource = certificados;
            StoreInput.Visibility = Visibility.Visible;
            StoreInput.SelectedIndex = 0;
            StatusText.Text = $"Encontrados {certificados.Count} certificados en el almacén. Elige uno.";
        }
        catch (System.Security.Cryptography.CryptographicException exception)
        {
            StatusText.Text = $"No se pudo abrir el almacén de Windows: {exception.Message}";
        }
    }

    private void OnStoreSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (StoreInput.SelectedItem is StoreCertificate)
        {
            CertificatePathInput.Text = string.Empty;
            TryLoad();
        }
    }

    /// <summary>Un certificado del almacén, con la etiqueta que se ve en la lista.</summary>
    private sealed class StoreCertificate(X509Certificate2 certificate)
    {
        public X509Certificate2 Certificate { get; } = certificate;

        public string Label { get; } =
            $"{PdfDigitalSigner.GetHolderName(certificate)} · hasta " +
            $"{certificate.NotAfter.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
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
