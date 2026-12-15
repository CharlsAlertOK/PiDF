using Microsoft.Maui.Graphics;

namespace PiDF.Mobile.Views;

/// <summary>
/// Página para firmar con el dedo. Devuelve los trazos en coordenadas de la vista;
/// quien la abre se encarga de pasarlos a la página del PDF.
/// </summary>
public sealed class SignaturePadPage : ContentPage
{
    private readonly FirmaDibujo _dibujo = new();
    private readonly TaskCompletionSource<bool> _terminado = new();
    private readonly GraphicsView _lienzo;
    private readonly Label _estado;
    private bool _cerrando;

    public SignaturePadPage()
    {
        Title = "Firma";
        BackgroundColor = Color.FromArgb("#10141A");

        _lienzo = new GraphicsView
        {
            Drawable = _dibujo,
            HeightRequest = 320,
            BackgroundColor = Colors.White,
        };

        _lienzo.StartInteraction += (_, e) =>
        {
            _dibujo.Empezar(e.Touches);
            _lienzo.Invalidate();
        };
        _lienzo.DragInteraction += (_, e) =>
        {
            _dibujo.Seguir(e.Touches);
            _lienzo.Invalidate();
        };
        _lienzo.EndInteraction += (_, e) =>
        {
            _dibujo.Terminar(e.Touches);
            _lienzo.Invalidate();
        };

        _estado = new Label
        {
            TextColor = Color.FromArgb("#A7B0BC"),
            Text = "Dibuja tu firma con el dedo dentro del recuadro.",
        };

        var borrar = new Button
        {
            Text = "Borrar",
            BackgroundColor = Color.FromArgb("#2A313C"),
            TextColor = Colors.White,
            CornerRadius = 10,
        };
        borrar.Clicked += (_, _) =>
        {
            _dibujo.Limpiar();
            _lienzo.Invalidate();
        };

        var listo = new Button
        {
            Text = "Usar esta firma",
            BackgroundColor = Color.FromArgb("#7C4DFF"),
            TextColor = Colors.White,
            CornerRadius = 10,
        };
        listo.Clicked += async (_, _) => await CerrarAsync(true);

        var cancelar = new Button
        {
            Text = "Cancelar",
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#A7B0BC"),
        };
        cancelar.Clicked += async (_, _) => await CerrarAsync(false);

        // Sin ScrollView alrededor del lienzo: si no, Android intercepta los trazos verticales como desplazamiento.
        Content = new VerticalStackLayout
        {
            Padding = 16,
            Spacing = 12,
            Children =
            {
                _estado,
                new Border
                {
                    Stroke = Color.FromArgb("#7C4DFF"),
                    StrokeThickness = 1,
                    Content = _lienzo,
                },
                new HorizontalStackLayout
                {
                    Spacing = 10,
                    Children = { borrar, listo, cancelar },
                },
            },
        };
    }

    /// <summary>Lista de trazos (cada uno con sus puntos) en coordenadas de la vista.</summary>
    public IReadOnlyList<IReadOnlyList<PointF>> Trazos => _dibujo.Trazos;

    /// <summary>Espera a que el usuario termine. Devuelve <c>true</c> si aceptó la firma.</summary>
    public Task<bool> EsperarAsync() => _terminado.Task;

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        if (!_cerrando)
        {
            _terminado.TrySetResult(false);
        }
    }

    private async Task CerrarAsync(bool aceptar)
    {
        if (_cerrando)
        {
            return;
        }

        if (aceptar && !_dibujo.HayAlgo())
        {
            _estado.Text = "Todavía no has dibujado nada.";
            return;
        }

        _cerrando = true;
        try
        {
            if (Navigation.ModalStack.Count > 0)
            {
                await Navigation.PopModalAsync(false);
            }
        }
        finally
        {
            _terminado.TrySetResult(aceptar);
        }
    }

    /// <summary>Dibuja los trazos y los guarda.</summary>
    private sealed class FirmaDibujo : IDrawable
    {
        private readonly List<IReadOnlyList<PointF>> _trazos = [];
        private List<PointF>? _actual;

        public IReadOnlyList<IReadOnlyList<PointF>> Trazos => _trazos;

        public bool HayAlgo() => _trazos.Any(t => t.Count > 1);

        public void Limpiar()
        {
            _trazos.Clear();
            _actual = null;
        }

        public void Empezar(PointF[]? toques)
        {
            if (toques is null || toques.Length == 0)
            {
                return;
            }

            _actual = [toques[0]];
            _trazos.Add(_actual);
        }

        public void Seguir(PointF[]? toques)
        {
            if (toques is null || toques.Length == 0 || _actual is null)
            {
                return;
            }

            _actual.Add(toques[0]);
        }

        public void Terminar(PointF[]? toques)
        {
            if (toques is { Length: > 0 } && _actual is not null)
            {
                _actual.Add(toques[0]);
            }

            _actual = null;
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            canvas.StrokeColor = Color.FromArgb("#111111");
            canvas.StrokeSize = 3;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeLineJoin = LineJoin.Round;

            foreach (var trazo in _trazos)
            {
                if (trazo.Count < 2)
                {
                    continue;
                }

                var camino = new PathF();
                camino.MoveTo(trazo[0].X, trazo[0].Y);

                for (var i = 1; i < trazo.Count; i++)
                {
                    camino.LineTo(trazo[i].X, trazo[i].Y);
                }

                canvas.DrawPath(camino);
            }
        }
    }
}
