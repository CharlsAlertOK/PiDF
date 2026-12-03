using System.Windows;
using System.Windows.Controls;

namespace PiDF.App.Views;

/// <summary>Diálogo mínimo para pedir la contraseña de apertura de un PDF.</summary>
public partial class PasswordDialog : Window
{
    private PasswordDialog()
    {
        InitializeComponent();
    }

    public static string? Ask(string message)
    {
        var dialog = new PasswordDialog();
        dialog.MessageText.Text = message;

        return dialog.ShowDialog() == true ? dialog.PasswordBox.Password : null;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
