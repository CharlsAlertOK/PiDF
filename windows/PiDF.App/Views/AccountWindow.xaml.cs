using System.Windows;
using PiDF.App.Cloud;

namespace PiDF.App.Views;

/// <summary>Ventana «Mi cuenta»: plan, puntos y equipos con la sesión abierta.</summary>
public partial class AccountWindow : Window
{
    private readonly AccountViewModel _viewModel;

    public AccountWindow(AccountViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        Loaded += async (_, _) => await viewModel.RefreshAsync();
    }

    /// <summary>Se llama cada vez que la ventana pasa a primer plano (por ejemplo al volver del pago).</summary>
    protected override async void OnActivated(EventArgs e)
    {
        base.OnActivated(e);

        if (IsLoaded)
        {
            await _viewModel.RefreshAsync();
        }
    }
}
