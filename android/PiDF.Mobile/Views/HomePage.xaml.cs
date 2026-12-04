using System.Globalization;
using PiDF.Labels;

namespace PiDF.Mobile.Views;

public partial class HomePage : ContentPage
{
    public HomePage()
    {
        InitializeComponent();

        // Si esto se muestra, las bibliotecas compartidas con Windows cargan en Android.
        var etiqueta = LabelSize.FourBySix;
        Estado.Text = string.Create(
            CultureInfo.InvariantCulture,
            $"Etiqueta 4×6: {etiqueta.WidthPoints:0} × {etiqueta.HeightPoints:0} pt · bibliotecas compartidas cargadas.");
    }

    private async void OnSesionClicked(object? sender, EventArgs e)
        => await DisplayAlertAsync("πDF", "La pantalla de sesión llega en el siguiente paso.", "Vale");
}
