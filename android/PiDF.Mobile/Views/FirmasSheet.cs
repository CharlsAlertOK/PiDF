using Microsoft.Maui.Controls.Shapes;

namespace PiDF.Mobile.Views;

/// <summary>Dibuja unos trazos de firma, escalados para que quepan en su recuadro.</summary>
internal sealed class DibujoFirma : IDrawable
{
    public IReadOnlyList<IReadOnlyList<PointF>> Trazos { get; init; } = [];

    public void Draw(ICanvas canvas, RectF rect)
    {
        var puntos = Trazos.SelectMany(trazo => trazo).ToList();
        if (puntos.Count < 2)
        {
            return;
        }

        var minX = puntos.Min(punto => punto.X);
        var maxX = puntos.Max(punto => punto.X);
        var minY = puntos.Min(punto => punto.Y);
        var maxY = puntos.Max(punto => punto.Y);
        var ancho = Math.Max(1f, maxX - minX);
        var alto = Math.Max(1f, maxY - minY);

        var escala = Math.Min((rect.Width - 20) / ancho, (rect.Height - 16) / alto);
        var desplazadoX = rect.X + ((rect.Width - (ancho * escala)) / 2) - (minX * escala);
        var desplazadoY = rect.Y + ((rect.Height - (alto * escala)) / 2) - (minY * escala);

        canvas.StrokeColor = Color.FromArgb("#111111");
        canvas.StrokeSize = 2.2f;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeLineJoin = LineJoin.Round;

        foreach (var trazo in Trazos)
        {
            if (trazo.Count < 2)
            {
                continue;
            }

            var camino = new PathF();
            camino.MoveTo((trazo[0].X * escala) + desplazadoX, (trazo[0].Y * escala) + desplazadoY);

            for (var i = 1; i < trazo.Count; i++)
            {
                camino.LineTo((trazo[i].X * escala) + desplazadoX, (trazo[i].Y * escala) + desplazadoY);
            }

            canvas.DrawPath(camino);
        }
    }
}

/// <summary>
/// Firmas guardadas con su vista previa. Devuelve el índice elegido, -1 si se
/// quiere dibujar una nueva, o null si se cierra.
/// </summary>
internal sealed class FirmasSheet : ContentPage
{
    private readonly TaskCompletionSource<int?> _elegida = new();
    private bool _cerrando;

    private FirmasSheet(IReadOnlyList<(string Nombre, IReadOnlyList<IReadOnlyList<PointF>> Trazos)> firmas)
    {
        BackgroundColor = Color.FromArgb("#CC000000");

        var lista = new VerticalStackLayout { Spacing = 10 };

        foreach (var (nombre, trazos) in firmas)
        {
            lista.Add(Firma(nombre, trazos));
        }

        var nueva = new Button
        {
            Text = "Dibujar una nueva…",
            HeightRequest = 48,
            FontAttributes = FontAttributes.Bold,
            BackgroundColor = Color.FromArgb("#4CD137"),
            TextColor = Colors.Black,
        };

        nueva.Clicked += async (_, _) => await ElegirAsync(-1);

        var contenido = new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                Cabecera(),
                new ScrollView
                {
                    Content = lista,
                    VerticalOptions = LayoutOptions.Start,
                    MaximumHeightRequest = 420,
                },
                nueva,
            },
        };

        var marco = new Border
        {
            BackgroundColor = Color.FromArgb("#161C24"),
            Stroke = Color.FromArgb("#2A3340"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 20 },
            Padding = new Thickness(18),
            MaximumHeightRequest = 620,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Content = contenido,
        };

        // Absorbe los toques dentro del diálogo para que no burbujeen al fondo y lo cierren.
        marco.GestureRecognizers.Add(new TapGestureRecognizer());

        var fondo = new Grid
        {
            Padding = new Thickness(14),
            Children = { marco },
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await ElegirAsync(null);
        fondo.GestureRecognizers.Add(toque);

        Content = fondo;
    }

    public static async Task<int?> MostrarAsync(
        Page desde,
        IReadOnlyList<(string Nombre, IReadOnlyList<IReadOnlyList<PointF>> Trazos)> firmas)
    {
        var panel = new FirmasSheet(firmas);
        await desde.Navigation.PushModalAsync(panel, true).ConfigureAwait(true);

        return await panel._elegida.Task.ConfigureAwait(true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        if (!_cerrando)
        {
            _elegida.TrySetResult(null);
        }
    }

    private View Cabecera()
    {
        var cabecera = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        cabecera.Add(
            new Label
            {
                Text = "Firmar el documento",
                FontSize = 17,
                FontAttributes = FontAttributes.Bold,
                TextColor = Colors.White,
                VerticalTextAlignment = TextAlignment.Center,
            },
            0);

        var cerrar = new Button
        {
            Text = "✕",
            FontSize = 15,
            TextColor = Color.FromArgb("#A7B0BC"),
            BackgroundColor = Colors.Transparent,
            Padding = new Thickness(6, 0),
            WidthRequest = 40,
        };

        cerrar.Clicked += async (_, _) => await ElegirAsync(null);
        cabecera.Add(cerrar, 1);

        return cabecera;
    }

    private View Firma(string nombre, IReadOnlyList<IReadOnlyList<PointF>> trazos)
    {
        var celda = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = Color.FromArgb("#2A3340"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(10),
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    new GraphicsView
                    {
                        Drawable = new DibujoFirma { Trazos = trazos },
                        HeightRequest = 84,
                        HorizontalOptions = LayoutOptions.Fill,
                    },
                    new Label
                    {
                        Text = nombre,
                        FontSize = 12,
                        TextColor = Color.FromArgb("#161C24"),
                        HorizontalTextAlignment = TextAlignment.Center,
                    },
                },
            },
        };

        var indice = _indiceSiguiente++;
        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await ElegirAsync(indice);
        celda.GestureRecognizers.Add(toque);

        return celda;
    }

    private int _indiceSiguiente;

    private async Task ElegirAsync(int? indice)
    {
        if (_cerrando)
        {
            return;
        }

        _cerrando = true;
        try
        {
            if (Navigation.ModalStack.Count > 0)
            {
                await Navigation.PopModalAsync(true).ConfigureAwait(true);
            }
        }
        finally
        {
            _elegida.TrySetResult(indice);
        }
    }
}
