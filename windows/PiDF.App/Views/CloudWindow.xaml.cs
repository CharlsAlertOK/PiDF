using System.Windows;
using PiDF.App.Cloud;

namespace PiDF.App.Views;

/// <summary>Ventana de la nube: sesión, servidor de impresión e historial.</summary>
public partial class CloudWindow : Window
{
    public CloudWindow(CloudViewModel viewModel)
    {
        InitializeComponent();

        DataContext = viewModel;

        // PasswordBox no admite enlace de datos: se copia a mano.
        PasswordEntry.PasswordChanged += (_, _) => viewModel.Password = PasswordEntry.Password;
        NewPasswordEntry.PasswordChanged += (_, _) => viewModel.NewPassword = NewPasswordEntry.Password;

        Loaded += async (_, _) => await viewModel.ResumeSessionAsync();
    }
}
