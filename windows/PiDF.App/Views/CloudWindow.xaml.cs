using System.Windows;
using PiDF.App.Cloud;

namespace PiDF.App.Views;

/// <summary>
/// Ventana «Cuenta y nube»: entrar, plan y puntos, equipos, impresoras compartidas, servidor
/// de impresión e historial, cada cosa en su pestaña.
/// </summary>
public partial class CloudWindow : Window
{
    private readonly CloudViewModel _viewModel;

    public CloudWindow(CloudViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        Account = viewModel.Account;
        DataContext = viewModel;

        // PasswordBox no admite enlace de datos: se copia a mano.
        PasswordEntry.PasswordChanged += (_, _) => viewModel.Password = PasswordEntry.Password;
        NewPasswordEntry.PasswordChanged += (_, _) => viewModel.NewPassword = NewPasswordEntry.Password;

        Sections.SelectedIndex = 0;

        Loaded += async (_, _) =>
        {
            await viewModel.ResumeSessionAsync();
            await Account.RefreshAsync();
        };
    }

    /// <summary>El menú lateral cambia la sección de la derecha.</summary>
    private void OnSectionSelected(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (Pages is not null && Sections.SelectedIndex >= 0)
        {
            Pages.SelectedIndex = Sections.SelectedIndex;
        }
    }

    /// <summary>Plan, puntos, equipos y compra, dentro de la misma ventana.</summary>
    public AccountViewModel Account { get; }
    private void OnOpenAccount(object sender, RoutedEventArgs e)
        => new AccountWindow(Account) { Owner = this }.ShowDialog();
}
