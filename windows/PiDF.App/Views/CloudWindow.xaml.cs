using System.Windows;
using PiDF.App.Cloud;

namespace PiDF.App.Views;

/// <summary>Ventana de la nube: sesión, servidor de impresión e historial.</summary>
public partial class CloudWindow : Window
{
    private readonly CloudViewModel _viewModel;

    public CloudWindow(CloudViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        // PasswordBox no admite enlace de datos: se copia a mano.
        PasswordEntry.PasswordChanged += (_, _) => viewModel.Password = PasswordEntry.Password;
        NewPasswordEntry.PasswordChanged += (_, _) => viewModel.NewPassword = NewPasswordEntry.Password;

        Loaded += async (_, _) => await viewModel.ResumeSessionAsync();
    }

    private void OnOpenAccount(object sender, RoutedEventArgs e)
    {
        var cuenta = new AccountViewModel(
            _viewModel.Client,
            _viewModel.ProjectUrl,
            _viewModel.ProjectKey,
            _viewModel.DeviceKey,
            _viewModel.AccountText);

        new AccountWindow(cuenta) { Owner = this }.ShowDialog();
    }
}
