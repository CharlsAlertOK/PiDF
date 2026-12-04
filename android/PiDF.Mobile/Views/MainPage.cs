using System.Globalization;
using PiDF.Cloud;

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
    private readonly Button _salir = new() { Text = "Salir", IsVisible = false, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };

    private SupabaseClient? _cliente;
    private CloudPrintService? _servicio;

    public MainPage()
    {
        Title = "πDF";

        var entrar = new Button { Text = "Entrar", BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
        entrar.Clicked += async (_, _) => await EntrarAsync();

        _enviar.Clicked += async (_, _) => await EnviarAsync();
        _salir.Clicked += async (_, _) => await SalirAsync();

#if DEBUG
        // Relleno de pruebas: así se entra pulsando «Entrar» sin teclear nada.
        // Solo existe en las compilaciones de Debug; Release no lo incluye.
        _correo.Text = "pidf.prueba@example.com";
        _clave.Text = "PiDF-prueba-2026!";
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
                    new Label { Text = "Envía documentos y etiquetas 4×6 al PC", TextColor = Color.FromArgb("#A7B0BC") },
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
                    _salir,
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
        _salir.IsVisible = true;
        _correo.IsVisible = false;
        _clave.IsVisible = false;

        _estado.Text = impresoras.Count == 0
            ? $"Sesión iniciada como {sesion.Email}, pero no hay impresoras compartidas contigo."
            : string.Create(CultureInfo.InvariantCulture, $"{sesion.Email} · {impresoras.Count} impresora(s) disponible(s).");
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
            _estado.Text = "Enviando a la nube…";

            await _servicio.SendAsync(
                archivo.FileName,
                memoria.ToArray(),
                new SendToPrinterOptions
                {
                    IsLabel = etiqueta,
                    PaperSize = etiqueta ? "4x6" : null,
                    PrinterName = _impresoras.SelectedItem as string,
                },
                CancellationToken.None);

            _estado.Text = $"Enviado. Se imprimirá en «{_impresoras.SelectedItem}» en cuanto el PC pueda.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo enviar: {exception.Message}";
        }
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
