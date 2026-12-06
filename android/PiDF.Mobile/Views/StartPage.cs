using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using PiDF.Pdf;

namespace PiDF.Mobile.Views;

/// <summary>
/// Pantalla de inicio. Lo normal es abrir un PDF y verlo: el visor manda. Lo demás
/// (crear desde fotos, imprimir a distancia) son opciones al lado, no la entrada.
/// </summary>
public sealed class StartPage : ContentPage
{
    private static readonly Color Tenue = Color.FromArgb("#A7B0BC");
    private static readonly Color Acento = Color.FromArgb("#4CD137");

    private readonly Label _estado = new() { TextColor = Tenue, FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };

    public StartPage()
    {
        Title = "πDF";
        BackgroundColor = Color.FromArgb("#10141A");

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24, 20, 28),
                Spacing = 14,
                Children =
                {
                    new Label { Text = "πDF", FontSize = 44, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label
                    {
                        Text = "Visor y editor de PDF. Gratis, sin cuenta y sin conexión.",
                        FontSize = 14,
                        TextColor = Tenue,
                    },
                    Accion("Abrir un PDF", "Del teléfono, Descargas o la nube", AbrirAsync, destacada: true),
                    Accion("Crear un PDF con fotos", "Una página por foto, tamaño carta", CrearDesdeFotosAsync),
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#1B2128") },
                    Accion("Imprimir a distancia", "Manda el PDF a las impresoras del PC", ImprimirAsync),
                    _estado,
                    new Label
                    {
                        Text = "Nada sale del teléfono salvo que tú lo envíes.",
                        FontSize = 11,
                        TextColor = Color.FromArgb("#6C7784"),
                    },
                },
            },
        };
    }

#if ANDROID
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = AbrirPendienteAsync();
    }

    /// <summary>Abre el PDF con el que otra app nos ha abierto a nosotros.</summary>
    private async Task AbrirPendienteAsync()
    {
        var (nombre, contenido) = await PdfIntent.LeerPendienteAsync();
        if (nombre is null || contenido is null)
        {
            return;
        }

        PdfIntent.Olvidar();

        try
        {
            _estado.Text = string.Empty;
            await Navigation.PushAsync(new ViewerPage(nombre, contenido));
        }
        catch (Exception exception)
        {
            Android.Util.Log.Error("PiDF", $"No se pudo abrir el PDF recibido: {exception}");
            _estado.Text = $"No se pudo abrir el PDF: {exception.Message}";
        }
    }
#endif

    private Border Accion(string titulo, string detalle, Func<Task> accion, bool destacada = false)
    {
        var texto = new VerticalStackLayout { Spacing = 2 };
        texto.Add(new Label
        {
            Text = titulo,
            FontSize = 17,
            FontAttributes = FontAttributes.Bold,
            TextColor = destacada ? Colors.Black : Colors.White,
        });
        texto.Add(new Label
        {
            Text = detalle,
            FontSize = 12,
            TextColor = destacada ? Color.FromArgb("#1F2A1C") : Tenue,
        });

        var contenido = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        contenido.Add(texto, 0);
        contenido.Add(
            new Label
            {
                Text = "›",
                FontSize = 22,
                VerticalTextAlignment = TextAlignment.Center,
                TextColor = destacada ? Colors.Black : Tenue,
            },
            1);

        var tarjeta = new Border
        {
            BackgroundColor = destacada ? Acento : Color.FromArgb("#161C24"),
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            Padding = new Thickness(18, 14),
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
            Content = contenido,
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) =>
        {
            try
            {
                await accion();
            }
            catch (Exception exception)
            {
                _estado.Text = $"No se pudo: {exception.Message}";
            }
        };

        tarjeta.GestureRecognizers.Add(toque);
        return tarjeta;
    }

    /// <summary>Abre un PDF del teléfono en el visor propio, sin enviarlo a ninguna parte.</summary>
    private async Task AbrirAsync()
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

        _estado.Text = string.Empty;
        await Navigation.PushAsync(new ViewerPage(archivo.FileName, memoria.ToArray()));
    }

    private async Task ImprimirAsync()
        => await Navigation.PushAsync(new RemotePrintPage());

    /// <summary>
    /// Convierte una o varias fotos en un PDF tamaño carta con una página por imagen,
    /// sin cuenta y sin conexión. Después se puede editar o enviar a imprimir.
    /// </summary>
    private async Task CrearDesdeFotosAsync()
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

        _estado.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"PDF creado con {paginas.Count} página(s).");

        await Navigation.PushAsync(new ViewerPage("Fotos.pdf", pdf));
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
