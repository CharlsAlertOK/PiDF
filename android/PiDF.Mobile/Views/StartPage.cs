using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using PiDF.Pdf;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Inicio: abrir un PDF manda. Debajo, los últimos documentos abiertos para
/// volver a ellos de un toque, y crear uno con fotos como opción secundaria.
/// </summary>
public sealed class StartPage : ContentPage
{
    private static readonly Color Tenue = Color.FromArgb("#A7B0BC");
    private static readonly Color Acento = Color.FromArgb("#4CD137");
    private static readonly Color Tarjeta = Color.FromArgb("#161C24");

    private readonly VerticalStackLayout _lista = new() { Spacing = 8 };
    private readonly Label _cuantos = new() { FontSize = 12, TextColor = Tenue, VerticalTextAlignment = TextAlignment.Center };
    private readonly Label _vacio = new()
    {
        Text = "Aquí saldrán los PDF que abras, para volver a ellos de un toque.",
        FontSize = 12,
        TextColor = Color.FromArgb("#6C7784"),
    };

    private readonly Label _estado = new() { FontSize = 12, TextColor = Tenue, LineBreakMode = LineBreakMode.WordWrap };

    public StartPage()
    {
        Title = "πDF";
        BackgroundColor = Color.FromArgb("#0D1117");

        var cuenta = new ToolbarItem { Text = "Cuenta", Order = ToolbarItemOrder.Primary };
        cuenta.Clicked += async (_, _) => await Navigation.PushAsync(new AccountPage());
        ToolbarItems.Add(cuenta);

        var abrir = new Button
        {
            Text = "Abrir un PDF",
            HeightRequest = 58,
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 18,
            BackgroundColor = Acento,
            TextColor = Colors.Black,
        };

        abrir.Clicked += async (_, _) => await AbrirAsync();

        var crear = new Button
        {
            Text = "Crear un PDF con fotos",
            HeightRequest = 50,
            FontSize = 14,
            CornerRadius = 14,
            BackgroundColor = Tarjeta,
            TextColor = Colors.White,
        };

        crear.Clicked += async (_, _) => await CrearDesdeFotosAsync();

        var enBlanco = new Button
        {
            Text = "Crear una hoja en blanco",
            HeightRequest = 50,
            FontSize = 14,
            CornerRadius = 14,
            BackgroundColor = Tarjeta,
            TextColor = Colors.White,
        };

        enBlanco.Clicked += async (_, _) => await CrearEnBlancoAsync();

        var cabecera = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        cabecera.Add(Titulo("Recientes"), 0);
        cabecera.Add(_cuantos, 1);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 18, 20, 28),
                Spacing = 20,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 4,
                        Children =
                        {
                            new Label { Text = "πDF", FontSize = 34, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                            new Label
                            {
                                Text = "Visor y editor de PDF. Gratis, sin cuenta y sin conexión.",
                                FontSize = 13,
                                TextColor = Tenue,
                            },
                        },
                    },
                    abrir,
                    new VerticalStackLayout
                    {
                        Spacing = 10,
                        Children =
                        {
                            cabecera,
                            _vacio,
                            _lista,
                        },
                    },
                    crear,
                    enBlanco,
                    Predeterminado(),
                    _estado,
                },
            },
        };

        RefrescarRecientes();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefrescarRecientes();
    }

    private static Label Titulo(string texto) => new()
    {
        Text = texto,
        FontSize = 13,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#8B96A5"),
    };

    /// <summary>Fila para pedirle a Android que abra los PDF con πDF.</summary>
    private View Predeterminado()
    {
#if ANDROID
        var boton = new Button
        {
            Text = "Elegir",
            FontSize = 12,
            Padding = new Thickness(12, 4),
            BackgroundColor = Color.FromArgb("#232B36"),
            TextColor = Colors.White,
        };

        boton.Clicked += async (_, _) => await HacerPredeterminadoAsync();

        var fila = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 10,
        };

        fila.Add(new Label
        {
            Text = "Abrir los PDF con πDF",
            FontSize = 13,
            TextColor = Colors.White,
            VerticalTextAlignment = TextAlignment.Center,
        }, 0);

        fila.Add(boton, 1);
        return fila;
#else
        return new BoxView { HeightRequest = 0 };
#endif
    }

#if ANDROID
    private async Task HacerPredeterminadoAsync()
    {
        await DisplayAlertAsync(
            "Abrir los PDF con πDF",
            "En la pantalla que se abre elige «Abrir de forma predeterminada» y marca πDF para los PDF. Android lo pregunta así por seguridad: ninguna app puede elegirse sola.",
            "Abrir los ajustes");

        try
        {
            var intent = new Android.Content.Intent(Android.Provider.Settings.ActionApplicationDetailsSettings);
            intent.SetData(Android.Net.Uri.Parse($"package:{AppInfo.Current.PackageName}"));
            intent.AddFlags(Android.Content.ActivityFlags.NewTask);
            Android.App.Application.Context.StartActivity(intent);
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudieron abrir los ajustes: {exception.Message}";
        }
    }
#endif

    private void RefrescarRecientes()
    {
        var entradas = Recientes.Leer();

        _lista.Clear();

        _cuantos.Text = entradas.Count == 1 ? "1 documento" : string.Create(CultureInfo.CurrentCulture, $"{entradas.Count} documentos");
        _cuantos.IsVisible = entradas.Count > 0;
        _vacio.IsVisible = entradas.Count == 0;

        foreach (var entrada in entradas)
        {
            _lista.Add(Fila(entrada));
        }
    }

    private View Fila(Reciente entrada)
    {
        var miniatura = new Border
        {
            BackgroundColor = Color.FromArgb("#F2F4F7"),
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            WidthRequest = 40,
            HeightRequest = 52,
            Padding = 2,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(6) },
            Content = entrada.Miniatura is not null && File.Exists(entrada.Miniatura)
                ? new Image { Source = ImageSource.FromFile(entrada.Miniatura), Aspect = Aspect.AspectFit }
                : new Label
                {
                    Text = "PDF",
                    FontSize = 10,
                    TextColor = Color.FromArgb("#6C7784"),
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                },
        };

        var textos = new VerticalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = entrada.Nombre,
                    FontSize = 14,
                    TextColor = Colors.White,
                    LineBreakMode = LineBreakMode.TailTruncation,
                    MaxLines = 1,
                },
                new Label { Text = entrada.Detalle, FontSize = 11, TextColor = Tenue },
            },
        };

        var quitar = new Button
        {
            Text = "✕",
            FontSize = 12,
            WidthRequest = 34,
            HeightRequest = 34,
            Padding = 0,
            CornerRadius = 17,
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#6C7784"),
        };

        quitar.Clicked += (_, _) =>
        {
            Recientes.Borrar(entrada);
            RefrescarRecientes();
        };

        var fila = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            ],
            ColumnSpacing = 12,
        };

        fila.Add(miniatura, 0);
        fila.Add(textos, 1);
        fila.Add(quitar, 2);

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await AbrirDeRecientesAsync(entrada);
        fila.GestureRecognizers.Add(toque);

        return new Border
        {
            BackgroundColor = Tarjeta,
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            Padding = new Thickness(10, 8),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Content = fila,
        };
    }

    private async Task AbrirDeRecientesAsync(Reciente entrada)
    {
        try
        {
            var contenido = await File.ReadAllBytesAsync(entrada.Ruta);
            await Navigation.PushAsync(new ViewerPage(entrada.Nombre, contenido));
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir «{entrada.Nombre}»: {exception.Message}";
            Recientes.Borrar(entrada);
            RefrescarRecientes();
        }
    }

    /// <summary>Abre un PDF del teléfono y lo apunta en los recientes.</summary>
    private async Task AbrirAsync()
    {
        try
        {
            var archivo = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Elige el PDF para verlo",
                FileTypes = FilePickerFileType.Pdf,
            });

            if (archivo is null)
            {
                return;
            }

            using var original = await archivo.OpenReadAsync();
            using var memoria = new MemoryStream();
            await original.CopyToAsync(memoria);

            var contenido = memoria.ToArray();

            await Navigation.PushAsync(new ViewerPage(archivo.FileName, contenido));
            await Recientes.GuardarAsync(archivo.FileName, contenido);
            RefrescarRecientes();
            _estado.Text = string.Empty;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir: {exception.Message}";
        }
    }

    /// <summary>Crea un documento nuevo con una página en blanco y lo abre.</summary>
    private async Task CrearEnBlancoAsync()
    {
        try
        {
            var pdf = PdfPageOperations.CreateBlankDocument();
            const string nombre = "Hoja en blanco.pdf";

            await Navigation.PushAsync(new ViewerPage(nombre, pdf));
            await Recientes.GuardarAsync(nombre, pdf);
            RefrescarRecientes();

            _estado.Text = "Hoja en blanco creada.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo crear el documento: {exception.Message}";
        }
    }

    /// <summary>
    /// Convierte una o varias fotos en un PDF tamaño carta con una página por imagen,
    /// sin cuenta y sin conexión. Después se puede editar o enviar a imprimir.
    /// </summary>
    private async Task CrearDesdeFotosAsync()
    {
        try
        {
            var archivos = await FilePicker.Default.PickMultipleAsync(new PickOptions
            {
                PickerTitle = "Elige las fotos",
                FileTypes = FilePickerFileType.Images,
            });

            var elegidas = archivos?.ToList() ?? [];
            if (elegidas.Count == 0)
            {
                return;
            }

            _estado.Text = "Preparando las fotos…";

            var paginas = new List<byte[]>(elegidas.Count);
            foreach (var archivo in elegidas)
            {
                using var origen = await archivo.OpenReadAsync();
                paginas.Add(await APdfJpegAsync(origen));
            }

            _estado.Text = "Montando el PDF…";
            var pdf = ImageToPdf.FromJpegsFitToPage(paginas, 612, 792);

            await Navigation.PushAsync(new ViewerPage("Fotos.pdf", pdf));
            await Recientes.GuardarAsync("Fotos.pdf", pdf);
            RefrescarRecientes();

            _estado.Text = string.Create(CultureInfo.CurrentCulture, $"PDF creado con {paginas.Count} página(s).");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo crear el PDF: {exception.Message}";
        }
    }

    /// <summary>
    /// Deja cualquier foto como JPEG razonable (máximo 2000 px de lado). Si ya es un
    /// JPEG pequeño se incrusta tal cual, sin recomprimir.
    /// </summary>
    private static async Task<byte[]> APdfJpegAsync(Stream origen)
    {
        using var memoria = new MemoryStream();
        await origen.CopyToAsync(memoria);
        var datos = memoria.ToArray();

        if (datos.Length > 4 && datos[0] == 0xFF && datos[1] == 0xD8)
        {
            var (ancho, alto) = ImageToPdf.ReadJpegSize(datos);
            if (Math.Max(ancho, alto) <= 2000)
            {
                return datos;
            }
        }

        using var imagen = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(new MemoryStream(datos));
        using var reducida = imagen.Downsize(2000, disposeOriginal: false);
        using var salida = new MemoryStream();
        reducida.Save(salida, ImageFormat.Jpeg, 0.85f);
        return salida.ToArray();
    }
}
