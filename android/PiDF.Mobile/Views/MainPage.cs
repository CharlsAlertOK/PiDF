using System.Globalization;
using PiDF.Cloud;
using PiDF.Labels;
using PiDF.Pdf;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Pantalla única de la primera entrega: entrar en la cuenta, ver las impresoras
/// compartidas y enviar un PDF a imprimir al PC.
/// </summary>
public sealed class MainPage : ContentPage
{
    // Clave pública (anon): es segura en el cliente, los permisos los decide RLS.
    private const string UrlProyecto = "https://gyzzubmlwlgjmvzdbmvi.supabase.co";
    private const string ClavePublica = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imd5enp1Ym1sd2xnam12emRibXZpIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTYzMzIzNTQsImV4cCI6MjExMTkwODM1NH0.F7TkLHJIfIhjisWicL0N1c2rdo47KhgcbXb8uNDTxUI";
    private const string ClaveToken = "pidf.refresh";

    private readonly Entry _correo = new() { Placeholder = "correo@ejemplo.com", Keyboard = Keyboard.Email, TextColor = Colors.White };
    private readonly Entry _clave = new() { Placeholder = "contraseña", IsPassword = true, TextColor = Colors.White };
    private readonly Label _estado = new() { TextColor = Color.FromArgb("#A7B0BC"), LineBreakMode = LineBreakMode.WordWrap };
    private readonly Picker _impresoras = new() { Title = "Impresora", TextColor = Colors.White };
    private readonly Switch _esEtiqueta = new() { IsToggled = true, OnColor = Color.FromArgb("#4CD137") };
    private readonly Button _enviar = new() { Text = "Elegir PDF y enviar", IsVisible = false, BackgroundColor = Color.FromArgb("#4CD137"), TextColor = Colors.Black };
    private readonly Button _ver = new() { Text = "Abrir y ver un PDF", BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
    private readonly Button _crear = new() { Text = "Crear un PDF con fotos", BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
    private readonly Button _salir = new() { Text = "Salir", IsVisible = false, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
    private readonly Button _actualizar = new() { Text = "Actualizar historial", IsVisible = false, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
    private readonly VerticalStackLayout _historial = new() { Spacing = 8 };
    private readonly Label _resumenHistorial = new() { FontSize = 12, TextColor = Color.FromArgb("#A7B0BC") };

    private SupabaseClient? _cliente;
    private CloudPrintService? _servicio;

    public MainPage()
    {
        Title = "πDF";

        var entrar = new Button { Text = "Entrar", BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
        entrar.Clicked += async (_, _) => await EntrarAsync();

        _enviar.Clicked += async (_, _) => await EnviarAsync();
        _ver.Clicked += async (_, _) => await VerDocumentoAsync();
        _crear.Clicked += async (_, _) => await CrearDesdeFotosAsync();
        _salir.Clicked += async (_, _) => await SalirAsync();
        _actualizar.Clicked += async (_, _) => await RefrescarHistorialAsync();

#if DEBUG
        // Relleno de pruebas: así se entra pulsando «Entrar» casi sin teclear nada.
        // La contraseña NO se guarda en el repositorio: este proyecto es público y
        // la cuenta existe de verdad en la nube. Se escribe una vez; luego la
        // sesión queda guardada con SecureStorage.
        _correo.Text = "pidf.prueba@example.com";
#endif

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 12,
                Children =
                {
                    new Label { Text = "πDF", FontSize = 40, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = "Edita, firma y recorta en el móvil. Envía a imprimir al PC", TextColor = Color.FromArgb("#A7B0BC") },
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#1B2128") },
                    _correo,
                    _clave,
                    entrar,
                    _estado,
                    new Label { Text = "Impresora del PC", TextColor = Color.FromArgb("#A7B0BC") },
                    _impresoras,
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            new Label { Text = "Es etiqueta 4×6", TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center },
                            _esEtiqueta,
                        },
                    },
                    _enviar,
                    _ver,
                    _crear,
                    _salir,
                    new Label { Text = "Historial", FontSize = 18, TextColor = Colors.White },
                    _actualizar,
                    _resumenHistorial,
                    _historial,
                },
            },
        };

        _ = RestaurarAsync();
    }

    private static SupabaseClient CrearCliente()
        => new(new CloudOptions
        {
            Url = new Uri(UrlProyecto),
            AnonKey = ClavePublica,
            DeviceName = DeviceInfo.Current.Name ?? "Android",
            Platform = "android",
        });

    private async Task RestaurarAsync()
    {
        try
        {
            var token = await SecureStorage.Default.GetAsync(ClaveToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                _estado.Text = "Entra con tu correo para usar la impresora del PC.";
                return;
            }

            _estado.Text = "Continuando la sesión…";
            _cliente = CrearCliente();
            var sesion = await _cliente.ResumeAsync(token, CancellationToken.None);
            await CompletarSesionAsync(sesion);
        }
        catch (Exception exception)
        {
            _cliente = null;
            _estado.Text = $"No se pudo continuar la sesión: {exception.Message}";
        }
    }

    private async Task EntrarAsync()
    {
        if (string.IsNullOrWhiteSpace(_correo.Text) || string.IsNullOrWhiteSpace(_clave.Text))
        {
            _estado.Text = "Escribe el correo y la contraseña.";
            return;
        }

        try
        {
            _estado.Text = "Entrando…";
            _cliente = CrearCliente();
            var sesion = await _cliente.SignInAsync(_correo.Text.Trim(), _clave.Text, CancellationToken.None);
            _clave.Text = string.Empty;
            await CompletarSesionAsync(sesion);
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo entrar: {exception.Message}";
        }
    }

    private async Task CompletarSesionAsync(CloudSession sesion)
    {
        if (_cliente is null)
        {
            return;
        }

        await SecureStorage.Default.SetAsync(ClaveToken, sesion.RefreshToken);

        var cuenta = await CloudAccounts.EnsureAsync(_cliente, CancellationToken.None);
        var cuentas = await CloudAccounts.ListAsync(_cliente, CancellationToken.None);

        // Si te han compartido una cuenta con impresoras, se usa esa; si no, la tuya.
        CloudAccountInfo? elegida = null;
        foreach (var opcion in cuentas)
        {
            if (!opcion.IsMine && opcion.PrinterCount > 0)
            {
                elegida = opcion;
                break;
            }
        }

        elegida ??= cuentas.Count > 0 ? cuentas[0] : null;
        _servicio = new CloudPrintService(_cliente, elegida?.Id ?? cuenta.Id);

        var impresoras = await _servicio.GetPrintersAsync(CancellationToken.None);

        _impresoras.Items.Clear();
        foreach (var impresora in impresoras)
        {
            _impresoras.Items.Add(impresora.Name);
        }

        if (_impresoras.Items.Count > 0)
        {
            _impresoras.SelectedIndex = 0;
        }

        _enviar.IsVisible = true;
        _ver.IsVisible = true;
        _salir.IsVisible = true;
        _actualizar.IsVisible = true;
        _correo.IsVisible = false;
        _clave.IsVisible = false;

        _estado.Text = impresoras.Count == 0
            ? $"Sesión iniciada como {sesion.Email}, pero no hay impresoras compartidas contigo."
            : string.Create(CultureInfo.InvariantCulture, $"{sesion.Email} · {impresoras.Count} impresora(s) disponible(s).");

        await RefrescarHistorialAsync();
    }

    /// <summary>Historial de la cuenta: lo último enviado, con opción de verlo o borrarlo.</summary>
    private async Task RefrescarHistorialAsync()
    {
        if (_servicio is null || _cliente is null)
        {
            return;
        }

        try
        {
            var trabajos = await _servicio.GetHistoryAsync(30, CancellationToken.None);

            var pendientes = 0;
            foreach (var trabajo in trabajos)
            {
                if (trabajo.Status == PrintJobStatus.Pending || trabajo.Status == PrintJobStatus.Claimed || trabajo.Status == PrintJobStatus.Printing)
                {
                    pendientes++;
                }
            }

            _resumenHistorial.Text = pendientes == 0
                ? string.Create(CultureInfo.CurrentCulture, $"{trabajos.Count} trabajo(s), ninguno pendiente.")
                : string.Create(
                    CultureInfo.CurrentCulture,
                    $"{pendientes} pendiente(s) de {trabajos.Count}: se imprimirán en cuanto el PC esté encendido con el servidor activo.");

            _historial.Clear();
            if (trabajos.Count == 0)
            {
                _historial.Add(new Label { Text = "Todavía no has enviado nada.", TextColor = Color.FromArgb("#A7B0BC") });
                return;
            }

            foreach (var trabajo in trabajos)
            {
                _historial.Add(CrearFila(trabajo));
            }
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo leer el historial: {exception.Message}";
        }
    }

    private Grid CrearFila(PrintJob trabajo)
    {
        var nombre = new Label { Text = trabajo.FileName, TextColor = Colors.White };
        var detalle = new Label
        {
            Text = string.Create(
                CultureInfo.CurrentCulture,
                $"{trabajo.CreatedAt.ToLocalTime():g} · {JobPolicy.Describe(trabajo)}"),
            FontSize = 12,
            TextColor = Color.FromArgb("#A7B0BC"),
        };

        var ver = new Button
        {
            Text = "Ver",
            FontSize = 12,
            Padding = new Thickness(10, 4),
            BackgroundColor = Color.FromArgb("#1B2128"),
            TextColor = Colors.White,
        };

        ver.Clicked += async (_, _) => await VerAsync(trabajo);

        var borrar = new Button
        {
            Text = "Borrar",
            FontSize = 12,
            Padding = new Thickness(10, 4),
            BackgroundColor = Color.FromArgb("#2A1F22"),
            TextColor = Colors.White,
        };

        borrar.Clicked += async (_, _) => await BorrarAsync(trabajo);

        var texto = new VerticalStackLayout { Spacing = 2, Children = { nombre, detalle } };
        var botones = new HorizontalStackLayout { Spacing = 6, Children = { ver, borrar } };

        var grid = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            Padding = new Thickness(0, 6),
        };

        grid.Add(texto, 0);
        grid.Add(botones, 1);

        return grid;
    }

    private async Task VerAsync(PrintJob trabajo)
    {
        if (_cliente is null)
        {
            return;
        }

        try
        {
            _estado.Text = $"Descargando {trabajo.FileName}…";
            var contenido = await _cliente.DownloadFileAsync(
                CloudPrintService.BucketName,
                trabajo.StoragePath,
                CancellationToken.None);

            var ruta = Path.Combine(FileSystem.CacheDirectory, trabajo.FileName);
            await File.WriteAllBytesAsync(ruta, contenido);

            await Launcher.Default.OpenAsync(new OpenFileRequest(trabajo.FileName, new ReadOnlyFile(ruta)));
            _estado.Text = "Documento abierto.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir: {exception.Message}";
        }
    }

    private async Task BorrarAsync(PrintJob trabajo)
    {
        if (_servicio is null)
        {
            return;
        }

        var confirmar = await DisplayAlertAsync(
            "Borrar del historial",
            $"¿Borrar «{trabajo.FileName}» de la nube?",
            "Borrar",
            "Cancelar");

        if (!confirmar)
        {
            return;
        }

        try
        {
            await _servicio.DeleteAsync(trabajo, CancellationToken.None);
            _estado.Text = "Trabajo borrado.";
            await RefrescarHistorialAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo borrar: {exception.Message}";
        }
    }

    private async Task EnviarAsync()
    {
        if (_servicio is null || _impresoras.SelectedIndex < 0)
        {
            _estado.Text = "Elige una impresora.";
            return;
        }

        try
        {
            var archivo = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Elige el PDF",
                FileTypes = FilePickerFileType.Pdf,
            });

            if (archivo is null)
            {
                return;
            }

            _estado.Text = "Leyendo el documento…";
            using var original = await archivo.OpenReadAsync();
            using var memoria = new MemoryStream();
            await original.CopyToAsync(memoria);

            var etiqueta = _esEtiqueta.IsToggled;
            var bytes = memoria.ToArray();

            var aEnviar = new List<(string Nombre, byte[] Contenido)>();
            if (etiqueta)
            {
                _estado.Text = "Buscando etiquetas 4×6 en el documento…";
                aEnviar.AddRange(RecortarEtiquetas(archivo.FileName, bytes));
            }

            if (aEnviar.Count == 0)
            {
                aEnviar.Add((archivo.FileName, bytes));
            }

            _estado.Text = "Enviando a la nube…";

            foreach (var (nombre, contenido) in aEnviar)
            {
                await _servicio.SendAsync(
                    nombre,
                    contenido,
                    new SendToPrinterOptions
                    {
                        IsLabel = etiqueta,
                        PaperSize = etiqueta ? "4x6" : null,
                        PrinterName = _impresoras.SelectedItem as string,
                    },
                    CancellationToken.None);
            }

            _estado.Text = aEnviar.Count > 1
                ? $"Enviadas {aEnviar.Count} etiquetas 4×6. Se imprimirán en «{_impresoras.SelectedItem}»."
                : $"Enviado. Se imprimirá en «{_impresoras.SelectedItem}» en cuanto el PC pueda.";
            await RefrescarHistorialAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo enviar: {exception.Message}";
        }
    }

    /// <summary>Abre un PDF del teléfono en el visor propio, sin enviarlo a ninguna parte.</summary>
    private async Task VerDocumentoAsync()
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

            await Navigation.PushAsync(new ViewerPage(archivo.FileName, memoria.ToArray()));
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir: {exception.Message}";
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

            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"PDF creado con {paginas.Count} página(s).");

            await Navigation.PushAsync(new ViewerPage("Fotos.pdf", pdf));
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

    /// <summary>
    /// Recorta las etiquetas 4×6 que haya dentro de la hoja, en el propio móvil y sin
    /// perder calidad (el recorte es vectorial). Así al PC solo le llega lo que hay que
    /// imprimir y el resultado es idéntico al que se ve aquí.
    /// </summary>
    private static List<(string Nombre, byte[] Contenido)> RecortarEtiquetas(string nombre, byte[] contenido)
    {
        var resultado = new List<(string Nombre, byte[] Contenido)>();

        try
        {
            using var documento = PdfiumDocument.Load(contenido);

            var detectadas = LabelDetector
                .Order(LabelDetector.DetectDocument(
                    documento,
                    new LabelDetectionOptions { LabelSize = LabelSize.FourBySix },
                    cancellationToken: CancellationToken.None))
                .ToList();

            if (detectadas.Count == 0)
            {
                return resultado;
            }

            var recortadas = LabelExtractor.CreateSeparateDocuments(
                contenido,
                detectadas,
                new LabelExportOptions { LabelSize = LabelSize.FourBySix, RotateToFitLabel = true });

            var baseNombre = Path.GetFileNameWithoutExtension(nombre);
            for (var i = 0; i < recortadas.Count; i++)
            {
                resultado.Add(($"{baseNombre}-etiqueta-{i + 1}.pdf", recortadas[i]));
            }
        }
        catch (Exception)
        {
            // Si el documento no se puede analizar, se envía tal cual: mejor eso que nada.
            resultado.Clear();
        }

        return resultado;
    }

    private async Task SalirAsync()
    {
        SecureStorage.Default.Remove(ClaveToken);
        _cliente?.Dispose();
        _cliente = null;
        _servicio = null;

        _correo.IsVisible = true;
        _clave.IsVisible = true;
        _enviar.IsVisible = false;
        _salir.IsVisible = false;
        _impresoras.Items.Clear();
        _estado.Text = "Sesión cerrada.";

        await Task.CompletedTask;
    }
}
