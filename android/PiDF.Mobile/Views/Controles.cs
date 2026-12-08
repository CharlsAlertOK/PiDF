using Microsoft.Maui.Controls.Shapes;

namespace PiDF.Mobile.Views;

/// <summary>Piezas de interfaz compartidas, para no repetir la misma estructura en cada pantalla.</summary>
internal static class Controles
{
    /// <summary>Botón con un icono SVG a la izquierda del texto.</summary>
    public static Border Boton(
        string icono,
        string texto,
        Color fondo,
        Color colorTexto,
        Func<Task> accion,
        double alto = 52,
        double tamano = 15)
    {
        var contenido = new HorizontalStackLayout
        {
            Spacing = 10,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Microsoft.Maui.Controls.Shapes.Path
                {
                    Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(icono),
                    Stroke = colorTexto,
                    StrokeThickness = 1.8,
                    StrokeLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Aspect = Stretch.Uniform,
                    WidthRequest = 20,
                    HeightRequest = 20,
                    VerticalOptions = LayoutOptions.Center,
                },
                new Label
                {
                    Text = texto,
                    FontSize = tamano,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = colorTexto,
                    VerticalTextAlignment = TextAlignment.Center,
                },
            },
        };

        var boton = new Border
        {
            BackgroundColor = fondo,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            HeightRequest = alto,
            Padding = new Thickness(16, 0),
            Content = contenido,
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await accion();
        boton.GestureRecognizers.Add(toque);

        return boton;
    }
}
