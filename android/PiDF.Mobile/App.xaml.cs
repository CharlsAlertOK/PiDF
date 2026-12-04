using PiDF.Mobile.Views;

namespace PiDF.Mobile;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState)
        => new(new NavigationPage(new MainPage()));
}
