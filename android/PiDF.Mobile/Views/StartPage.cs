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

        var abrir = Controles.Boton(
            "M5 3h9l5 5v13H5zM14 3v5h5",
            "Abrir un PDF",
            Acento,
            Colors.Black,
            AbrirAsync,
            alto: 58,
            tamano: 17);

        var crear = Controles.Boton(
            "M3 5h18v14H3zM3 15l5-5 4 4 3-3 6 6M15.5 9.5a1 1 0 1 1-2 0 1 1 0 0 1 2 0",
            "Crear un PDF con fotos",
            Tarjeta,
            Colors.White,
            CrearDesdeFotosAsync,
            alto: 50,
            tamano: 14);

        var enBlanco = Controles.Boton(
            "M7 3h7l4 4v14H7zM14 3v4h4M12 11v6M9 14h6",
            "Crear una hoja en blanco",
            Tarjeta,
            Colors.White,
            CrearEnBlancoAsync,
            alto: 50,
            tamano: 14);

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

            // Primero los recientes (usan PDFium en segundo plano) y después el
            // visor (renderiza al aparecer): así el motor no se toca en dos hilos.
            await Recientes.GuardarAsync(archivo.FileName, contenido);
            RefrescarRecientes();
            await Navigation.PushAsync(new ViewerPage(archivo.FileName, contenido));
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

            await Recientes.GuardarAsync(nombre, pdf);
            RefrescarRecientes();
            await Navigation.PushAsync(new ViewerPage(nombre, pdf));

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

            await Recientes.GuardarAsync("Fotos.pdf", pdf);
            RefrescarRecientes();
            await Navigation.PushAsync(new ViewerPage("Fotos.pdf", pdf));

            _estado.Text = string.Create(CultureInfo.CurrentCulture, $"PDF creado con {paginas.Count} página(s).");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo crear el PDF: {exception.Message}";
        }
    }

    /// <summary>
    /// Deja cualquier foto como JPEG razonable (máximo 2000 px de lado). Si ya es un
    /// JPEG pequeño y derecho se incrusta tal cual, sin recomprimir.
    /// </summary>
    private static async Task<byte[]> APdfJpegAsync(Stream origen)
    {
        using var memoria = new MemoryStream();
        await origen.CopyToAsync(memoria);
        var datos = memoria.ToArray();

        if (datos.Length > 4 && datos[0] == 0xFF && datos[1] == 0xD8)
        {
            var (ancho, alto) = ImageToPdf.ReadJpegSize(datos);

#if ANDROID
            // Las fotos verticales de la cámara guardan la orientación en el EXIF y
            // vienen giradas: si no se corrige, salen tumbadas en el PDF.
            var orientacion = LeerOrientacionExif(datos);
            if (Math.Max(ancho, alto) <= 2000 && orientacion == OrientacionNormal)
            {
                return datos;
            }

            return await ReencodificarJpegAsync(datos, orientacion);
#else
            if (Math.Max(ancho, alto) <= 2000)
            {
                return datos;
            }
#endif
        }

        using var fuente = new MemoryStream(datos);
        using var imagen = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(fuente)
            ?? throw new InvalidOperationException("No se pudo leer la foto elegida.");
        using var reducida = imagen.Downsize(2000, disposeOriginal: false);
        using var salida = new MemoryStream();
        reducida.Save(salida, ImageFormat.Jpeg, 0.85f);
        return salida.ToArray();
    }

#if ANDROID
    // El binding de .NET para Android no expone las constantes ORIENTATION_* de
    // ExifInterface (solo las etiquetas TAG_*), así que se usan los valores EXIF:
    // 1 normal, 2 espejo, 3 giro 180, 4 volteo vertical, 5 transponer,
    // 6 giro 90, 7 transversal, 8 giro 270.
    private const int OrientacionNormal = 1;
    private const int OrientacionVolteoHorizontal = 2;
    private const int OrientacionRotar180 = 3;
    private const int OrientacionVolteoVertical = 4;
    private const int OrientacionTransponer = 5;
    private const int OrientacionRotar90 = 6;
    private const int OrientacionTransversal = 7;
    private const int OrientacionRotar270 = 8;

    /// <summary>Orientación del EXIF de un JPEG, o «normal» si no se puede leer.</summary>
    private static int LeerOrientacionExif(byte[] datos)
    {
        try
        {
            using var flujo = new MemoryStream(datos);
            var exif = new Android.Media.ExifInterface(flujo);
            return exif.GetAttributeInt(
                Android.Media.ExifInterface.TagOrientation,
                OrientacionNormal);
        }
        catch (Exception)
        {
            return OrientacionNormal;
        }
    }

    /// <summary>Re-encoda el JPEG con la orientación del EXIF aplicada y 2000 px como máximo.</summary>
    private static async Task<byte[]> ReencodificarJpegAsync(byte[] datos, int orientacion)
        => await Task.Run(() =>
        {
            var medidas = new Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
            using (var flujo = new MemoryStream(datos))
            {
                _ = Android.Graphics.BitmapFactory.DecodeStream(flujo, null, medidas);
            }

            var muestra = 1;
            while (Math.Max(medidas.OutWidth, medidas.OutHeight) / (muestra * 2) >= 2000)
            {
                muestra *= 2;
            }

            Android.Graphics.Bitmap? original = null;
            Android.Graphics.Bitmap? girado = null;
            try
            {
                using var flujo = new MemoryStream(datos);
                original = Android.Graphics.BitmapFactory.DecodeStream(
                    flujo,
                    null,
                    new Android.Graphics.BitmapFactory.Options { InSampleSize = muestra })
                    ?? throw new InvalidOperationException("No se pudo decodificar la foto.");

                var matriz = new Android.Graphics.Matrix();
                switch (orientacion)
                {
                    case OrientacionVolteoHorizontal:
                        matriz.SetScale(-1, 1);
                        break;
                    case OrientacionRotar180:
                        matriz.SetRotate(180);
                        break;
                    case OrientacionVolteoVertical:
                        matriz.SetRotate(180);
                        matriz.PostScale(-1, 1);
                        break;
                    case OrientacionTransponer:
                        matriz.SetRotate(90);
                        matriz.PostScale(-1, 1);
                        break;
                    case OrientacionRotar90:
                        matriz.SetRotate(90);
                        break;
                    case OrientacionTransversal:
                        matriz.SetRotate(-90);
                        matriz.PostScale(-1, 1);
                        break;
                    case OrientacionRotar270:
                        matriz.SetRotate(-90);
                        break;
                }

                girado = Android.Graphics.Bitmap.CreateBitmap(original, 0, 0, original.Width, original.Height, matriz, true);

                using var salida = new MemoryStream();
                if (!girado.Compress(Android.Graphics.Bitmap.CompressFormat.Jpeg!, 85, salida))
                {
                    throw new InvalidOperationException("No se pudo volver a comprimir la foto.");
                }

                return salida.ToArray();
            }
            finally
            {
                girado?.Dispose();
                original?.Dispose();
            }
        });
#endif
}
