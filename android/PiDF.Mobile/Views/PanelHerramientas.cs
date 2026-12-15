using Microsoft.Maui.Controls.Shapes;

namespace PiDF.Mobile.Views;

/// <summary>Una acción del panel: nombre, icono (geometría SVG) y si se pinta rellena.</summary>
internal sealed record AccionPanel(string Nombre, string Icono, bool Relleno = false);

/// <summary>Un grupo de acciones con su encabezado.</summary>
internal sealed record GrupoPanel(string Titulo, params AccionPanel[] Acciones);

/// <summary>
/// Panel centrado con las acciones agrupadas por categoría y un icono en cada una.
/// Sustituye a los menús de lista larga del visor y devuelve el nombre de la
/// acción elegida, o null si se cierra.
/// </summary>
internal sealed class PanelHerramientas : ContentPage
{
    private const int Columnas = 3;

    private readonly TaskCompletionSource<string?> _elegida = new();
    private bool _cerrando;

    private PanelHerramientas(string titulo, GrupoPanel[] grupos)
    {
        BackgroundColor = Color.FromArgb("#CC000000");

        var contenido = new VerticalStackLayout { Spacing = 16 };
        contenido.Add(Encabezado(titulo));

        foreach (var grupo in grupos)
        {
            contenido.Add(new Label
            {
                Text = grupo.Titulo,
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#4CD137"),
            });

            contenido.Add(Rejilla(grupo.Acciones));
        }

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
            Content = new ScrollView
            {
                Content = contenido,
                VerticalOptions = LayoutOptions.Start,
                MaximumHeightRequest = 560,
            },
        };

        // Absorbe los toques dentro del diálogo para que no burbujeen al fondo y lo cierren.
        marco.GestureRecognizers.Add(new TapGestureRecognizer());

        var fondo = new Grid
        {
            Padding = new Thickness(14),
            Children = { marco },
        };

        // Tocar fuera del recuadro cierra el panel.
        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await ElegirAsync(null);
        fondo.GestureRecognizers.Add(toque);

        Content = fondo;
        Title = titulo;
    }

    /// <summary>Abre el panel y espera a que se elija una acción.</summary>
    public static async Task<string?> MostrarAsync(Page desde, string titulo, GrupoPanel[] grupos)
    {
        var panel = new PanelHerramientas(titulo, grupos);
        await desde.Navigation.PushModalAsync(panel, true).ConfigureAwait(true);

        return await panel._elegida.Task.ConfigureAwait(true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        // Si se cierra con el botón Atrás, la espera termina sin acción. Cuando
        // se cierra por haber elegido algo, la acción ya está en marcha.
        if (!_cerrando)
        {
            _elegida.TrySetResult(null);
        }
    }

    private View Encabezado(string titulo)
    {
        var cabecera = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        cabecera.Add(
            new Label
            {
                Text = titulo,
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

    private Grid Rejilla(AccionPanel[] acciones)
    {
        var filas = (acciones.Length + Columnas - 1) / Columnas;

        var rejilla = new Grid
        {
            ColumnSpacing = 8,
            RowSpacing = 8,
            ColumnDefinitions = [.. Enumerable.Repeat(new ColumnDefinition(GridLength.Star), Columnas)],
            RowDefinitions = [.. Enumerable.Repeat(new RowDefinition(GridLength.Auto), filas)],
        };

        for (var i = 0; i < acciones.Length; i++)
        {
            rejilla.Add(Celda(acciones[i]), i % Columnas, i / Columnas);
        }

        return rejilla;
    }

    private View Celda(AccionPanel accion)
    {
        var celda = new Border
        {
            BackgroundColor = Color.FromArgb("#1E252F"),
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(6, 10),
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    Icono(accion),
                    new Label
                    {
                        Text = accion.Nombre,
                        FontSize = 10.5,
                        TextColor = Colors.White,
                        HorizontalTextAlignment = TextAlignment.Center,
                        MaxLines = 2,
                        LineBreakMode = LineBreakMode.TailTruncation,
                    },
                },
            },
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await ElegirAsync(accion.Nombre);
        celda.GestureRecognizers.Add(toque);

        return celda;
    }

    private static View Icono(AccionPanel accion)
    {
        var forma = new Microsoft.Maui.Controls.Shapes.Path
        {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(accion.Icono),
            Aspect = Stretch.Uniform,
            WidthRequest = 23,
            HeightRequest = 23,
            HorizontalOptions = LayoutOptions.Center,
        };

        if (accion.Relleno)
        {
            forma.Fill = Color.FromArgb("#4CD137");
        }
        else
        {
            forma.Stroke = Color.FromArgb("#4CD137");
            forma.StrokeThickness = 1.6;
            forma.StrokeLineCap = PenLineCap.Round;
            forma.StrokeLineJoin = PenLineJoin.Round;
        }

        return forma;
    }

    private async Task ElegirAsync(string? nombre)
    {
        if (_cerrando)
        {
            return;
        }

        // Se cierra primero y se resuelve después: así quien espera puede abrir
        // otro panel sin que se pisen las dos navegaciones modales.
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
            _elegida.TrySetResult(nombre);
        }
    }
}

/// <summary>Los dos menús del visor: el de los tres puntos y el de edición.</summary>
internal static class Menus
{
    /// <summary>Opciones de cada día, en el menú de los tres puntos.</summary>
    public static readonly GrupoPanel[] Visor = new[]
    {
        new GrupoPanel("ARCHIVO",
            new AccionPanel("Compartir el PDF", "M12 15V4M8 8l4-4 4 4M4 14v6h16v-6"),
            new AccionPanel("Imprimir en este dispositivo", "M8 3h8a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2M10 18h4M12 7v6M9.5 10.5 12 13l2.5-2.5"),
            new AccionPanel("Imprimir en el PC", "M7 9V3h10v6M7 19H5a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2h-2M7 15h10v6H7z"),
            new AccionPanel("Guardar como PNG", "M3 5h18v14H3zM3 15l5-5 4 4 3-3 6 6M15.5 9.5a1 1 0 1 1-2 0 1 1 0 0 1 2 0"),
            new AccionPanel("Guardar texto", "M5 5h14M12 5v14M9 19h6")),

        new GrupoPanel("VER",
            new AccionPanel("Buscar", "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14M16 16l4 4"),
            new AccionPanel("Girar", "M4 12a8 8 0 1 1 3 6M4 12V6M4 12h6"),
            new AccionPanel("Extraer", "M8 4H4v16h4M16 4h4v16h-4M8 12h8")),

        new GrupoPanel("EDITAR",
            new AccionPanel("Editar el documento", "M4 20h4L20 8l-4-4L4 16zM15 5l4 4")),
    };

    /// <summary>Tipos de anotación, con su icono.</summary>
    public static readonly GrupoPanel[] Anotar =
    [
        new GrupoPanel("ANOTAR",
            new AccionPanel("Resaltar", "M4 20h4L20 8l-4-4L4 16zM15 5l4 4"),
            new AccionPanel("Recuadro", "M4 5h16v14H4z"),
            new AccionPanel("Flecha", "M4 12h16M14 6l6 6-6 6"),
            new AccionPanel("Lápiz", "M4 20l1-5 11-11 4 4-11 11z"),
            new AccionPanel("Nota", "M5 3h9l5 5v13H5zM14 3v5h5M8 12h8M8 16h5")),
    ];

    /// <summary>Herramientas que cambian el documento, tras pulsar «Editar».</summary>
    public static readonly GrupoPanel[] Edicion = new[]
    {
        new GrupoPanel("PÁGINAS",
            new AccionPanel("Añadir una página en blanco", "M7 3h7l4 4v14H7zM14 3v4h4M12 11v6M9 14h6"),
            new AccionPanel("Borrar esta página", "M4 7h16M9 7V4h6v3M6 7l1 14h10l1-14M10 11v6M14 11v6"),
            new AccionPanel("Mover esta página", "M12 4v16M4 12h16M9 7l3-3 3 3M9 17l3 3 3-3M7 9l-3 3 3 3M17 9l3 3-3 3"),
            new AccionPanel("Dividir en páginas", "M12 3v18M4 8h16M4 16h16"),
            new AccionPanel("Unir con otro PDF", "M8 4H4v16h4M16 4h4v16h-4M8 12h8"),
            new AccionPanel("Insertar otro PDF", "M12 3v10M8 9l4 4 4-4M4 16v5h16v-5")),

        new GrupoPanel("ANOTAR Y EDITAR",
            new AccionPanel("Anotar", "M4 20h4L20 8l-4-4L4 16zM15 5l4 4"),
            new AccionPanel("Escribir texto", "M4 20l1-5 11-11 4 4-11 11z"),
            new AccionPanel("Tapar una zona", "M4 4h16v16H4z", true),
            new AccionPanel("Recortar zona", "M6 3v14h14M3 6h14v14")),

        new GrupoPanel("SEGURIDAD",
            new AccionPanel("Redactar una zona", "M3 7h18v10H3zM7 12h10"),
            new AccionPanel("Documento y seguridad", "M6 11h12v9H6zM9 11V8a3 3 0 0 1 6 0v3")),

        new GrupoPanel("FIRMAR",
            new AccionPanel("Firmar", "M3 17c4 0 3-8 7-8s3 8 7 8M3 20h18"),
            new AccionPanel("Firmar dibujando", "M4 16c3-8 5 2 8-3s4 5 8 5M4 20h16"),
            new AccionPanel("Mi firma guardada", "M3 6h6l2 2h10v10H3zM9 13l2 2 4-4")),

        new GrupoPanel("ETIQUETAS",
            new AccionPanel("Escanear las etiquetas 4×6", "M4 5h11l5 5v9H4zM15 5v5h5")),
    };
}
