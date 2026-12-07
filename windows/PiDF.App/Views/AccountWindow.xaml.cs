using System.Windows;
using PiDF.App.Cloud;

namespace PiDF.App.Views;

/// <summary>
/// Ventana «Cuenta»: entrar o crear la cuenta, plan y puntos, equipos con la sesión abierta
/// e impresoras compartidas.
/// </summary>
public partial class AccountWindow : Window
{
    private readonly AccountViewModel _viewModel;

    public AccountWindow(AccountViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        // PasswordBox no admite enlace de datos: se copia a mano.
        PasswordEntry.PasswordChanged += (_, _) => viewModel.Cloud.Password = PasswordEntry.Password;
        NewPasswordEntry.PasswordChanged += (_, _) => viewModel.Cloud.NewPassword = NewPasswordEntry.Password;

        Loaded += async (_, _) => await viewModel.RefreshAsync();
    }
}
