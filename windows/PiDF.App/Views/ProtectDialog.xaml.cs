using System.Windows;
using PiDF.PdfWrite;

namespace PiDF.App.Views;

/// <summary>Pide la contraseña de apertura y los permisos para cifrar el documento.</summary>
public partial class ProtectDialog : Window
{
    public ProtectDialog()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            UserPasswordInput.Focus();
            UpdateWarning();
        };

        UserPasswordInput.PasswordChanged += (_, _) => UpdateWarning();
        UserRepeatInput.PasswordChanged += (_, _) => UpdateWarning();
        PrintCheck.Checked += (_, _) => UpdateWarning();
        PrintCheck.Unchecked += (_, _) => UpdateWarning();
    }

    /// <summary>Contraseña que pedirá el documento al abrirse.</summary>
    public string UserPassword => UserPasswordInput.Password;

    /// <summary>Contraseña del propietario, o <c>null</c> para que se genere una.</summary>
    public string? OwnerPassword =>
        OwnerPasswordInput.Password.Length > 0 ? OwnerPasswordInput.Password : null;

    /// <summary>Permisos elegidos.</summary>
    public PdfPermissions Permissions => new()
    {
        Print = PrintCheck.IsChecked == true,
        PrintHighQuality = PrintCheck.IsChecked == true && HighQualityCheck.IsChecked == true,
        Copy = CopyCheck.IsChecked == true,
        Modify = ModifyCheck.IsChecked == true,
        Annotate = AnnotateCheck.IsChecked == true,
        FillForms = FormsCheck.IsChecked == true,
        Assemble = AssembleCheck.IsChecked == true,
    };

    private void UpdateWarning()
    {
        if (UserPasswordInput.Password.Length == 0)
        {
            WarningText.Text = "Escribe una contraseña de apertura.";
            return;
        }

        if (UserPasswordInput.Password != UserRepeatInput.Password)
        {
            WarningText.Text = "Las dos contraseñas no coinciden.";
            return;
        }

        if (UserPasswordInput.Password.Length < 6)
        {
            WarningText.Text = "Usa al menos 6 caracteres: con menos, el cifrado se rompe fácilmente.";
            return;
        }

        WarningText.Text = Permissions.Print
            ? "Se guardará una copia cifrada con AES-256. Guarda la contraseña: sin ella no se puede abrir."
            : "Se guardará una copia cifrada con AES-256 sin permiso de impresión. Guarda la contraseña: sin ella no se puede abrir.";
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (UserPasswordInput.Password.Length < 6)
        {
            WarningText.Text = "La contraseña debe tener al menos 6 caracteres.";
            UserPasswordInput.Focus();
            return;
        }

        if (UserPasswordInput.Password != UserRepeatInput.Password)
        {
            WarningText.Text = "Las dos contraseñas no coinciden.";
            UserRepeatInput.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
