using System.Globalization;
using Microsoft.Maui.Controls.Shapes;
using PiDF.Cloud;

namespace PiDF.Mobile.Views;

/// <summary>
/// Mi cuenta: crearla, entrar, ver el plan y los puntos, pagar la licencia,
/// cambiar la contraseña y ver qué impresoras hay disponibles para imprimir.
/// </summary>
public sealed class AccountPage : ContentPage
{
    private readonly Entry _correo = new() { Placeholder = "correo@ejemplo.com", Keyboard = Keyboard.Email, TextColor = Colors.White };
    private readonly Entry _clave = new() { Placeholder = "contraseña", IsPassword = true, TextColor = Colors.White };
    private readonly Button _entrar = new() { Text = "Entrar", BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };
    private readonly Button _crearCuenta = new() { Text = "Crear una cuenta", BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };
    private readonly Button _olvide = new() { Text = "He olvidado la contraseña", FontSize = 12, BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#8FB3D9") };
    private readonly VerticalStackLayout _bloqueEntrada = new() { Spacing = 10 };

    private readonly Label _email = new() { FontAttributes = FontAttributes.Bold, FontSize = 16, TextColor = Colors.White };
    private readonly Label _plan = new() { TextColor = Color.FromArgb("#A7B0BC") };
    private readonly Label _puntos = new() { FontSize = 12, TextColor = Color.FromArgb("#A7B0BC") };
    private readonly Button _pagar = new() { Text = "Pagar la licencia", HeightRequest = 48, FontAttributes = FontAttributes.Bold, BackgroundColor = Color.FromArgb("#4CD137"), TextColor = Colors.Black };
    private readonly Button _suscripcion = new() { Text = "Gestionar la suscripción", BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };
    private readonly Button _cambiarClave = new() { Text = "Cambiar la contraseña", BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };
    private readonly Button _salir = new() { Text = "Salir", BackgroundColor = Color.FromArgb("#2A1F22"), TextColor = Colors.White };
    private readonly VerticalStackLayout _bloqueSesion = new() { Spacing = 10 };

    private readonly Label _estado = new() { TextColor = Color.FromArgb("#A7B0BC"), LineBreakMode = LineBreakMode.WordWrap };

    private readonly VerticalStackLayout _listaImpresoras = new() { Spacing = 4 };
    private readonly Button _refrescar = new() { Text = "Buscar", FontSize = 12, Padding = new Thickness(10, 4), BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };
    private readonly Picker _impresoras = new() { Title = "Impresora", TextColor = Colors.White };
    private readonly Switch _esEtiqueta = new() { IsToggled = true, OnColor = Color.FromArgb("#4CD137") };
    private readonly Button _enviar = new()
    {
        Text = "Elegir PDF y enviar",
        HeightRequest = 52,
        FontAttributes = FontAttributes.Bold,
        BackgroundColor = Color.FromArgb("#4CD137"),
        TextColor = Colors.Black,
    };

    private readonly VerticalStackLayout _historial = new() { Spacing = 8 };
    private readonly Label _resumenHistorial = new() { FontSize = 12, TextColor = Color.FromArgb("#A7B0BC") };
    private readonly Button _actualizar = new() { Text = "Actualizar", FontSize = 12, Padding = new Thickness(10, 4), BackgroundColor = Color.FromArgb("#232B36"), TextColor = Colors.White };

    private readonly VerticalStackLayout _listaDispositivos = new() { Spacing = 8 };
    private readonly Button _cerrarOtros = new() { Text = "Cerrar la sesión en los demás equipos", FontSize = 12, BackgroundColor = Color.FromArgb("#2A1F22"), TextColor = Colors.White };

    private readonly List<Nube.ImpresoraDisponible> _disponibles = [];
    private readonly Border _tarjetaImpresoras;
    private readonly Border _tarjetaEnviar;
    private readonly Border _tarjetaDispositivos;
    private SupabaseClient? _cliente;
    private CloudPrintService? _servicio;

    /// <summary>Una sola operación de sesión a la vez: restaurar y entrar no deben pisarse.</summary>
    private readonly SemaphoreSlim _sesion = new(1, 1);

    public AccountPage()
    {
        Title = "Cuenta";
        BackgroundColor = Color.FromArgb("#0D1117");

        _entrar.Clicked += async (_, _) => await EntrarAsync();
        _crearCuenta.Clicked += async (_, _) => await CrearCuentaAsync();
        _olvide.Clicked += async (_, _) => await RecuperarClaveAsync();
        _pagar.Clicked += async (_, _) => await PagarAsync();
        _suscripcion.Clicked += async (_, _) => await SuscripcionAsync();
        _cambiarClave.Clicked += async (_, _) => await CambiarClaveAsync();
        _salir.Clicked += async (_, _) => await SalirAsync();
        _refrescar.Clicked += async (_, _) => await CargarImpresorasAsync();
        _enviar.Clicked += async (_, _) => await EnviarAsync();
        _actualizar.Clicked += async (_, _) => await RefrescarHistorialAsync();
        _cerrarOtros.Clicked += async (_, _) => await CerrarOtrasSesionesAsync();

#if DEBUG
        // Relleno de pruebas: así se entra pulsando «Entrar» casi sin teclear nada.
        // La contraseña NO se guarda en el repositorio: este proyecto es público y
        // la cuenta existe de verdad en la nube. Se escribe una vez; luego la
        // sesión queda guardada con SecureStorage.
        _correo.Text = "pidf.prueba@example.com";
#endif

        _bloqueEntrada.Add(_correo);
        _bloqueEntrada.Add(_clave);
        _bloqueEntrada.Add(_entrar);
        _bloqueEntrada.Add(_crearCuenta);
        _bloqueEntrada.Add(_olvide);

        _bloqueSesion.Add(_email);
        _bloqueSesion.Add(_plan);
        _bloqueSesion.Add(_puntos);
        _bloqueSesion.Add(_pagar);
        _bloqueSesion.Add(_suscripcion);
        _bloqueSesion.Add(_cambiarClave);
        _bloqueSesion.Add(_salir);
        _bloqueSesion.IsVisible = false;

        _tarjetaImpresoras = Tarjeta("IMPRESORAS DISPONIBLES", _listaImpresoras, _refrescar);
        _tarjetaImpresoras.IsVisible = false;

        _tarjetaEnviar = Tarjeta(
            "ENVIAR A IMPRIMIR",
            _impresoras,
            Fila("Es etiqueta 4×6", _esEtiqueta),
            _enviar,
            new Label
            {
                Text = "Se imprime en el PC que tenga el servidor de πDF encendido. Para usar las impresoras del propio móvil, abre el documento y elige «Imprimir en este dispositivo».",
                FontSize = 11,
                TextColor = Color.FromArgb("#6C7784"),
            });
        _tarjetaEnviar.IsVisible = false;

        _tarjetaDispositivos = Tarjeta(
            "DISPOSITIVOS CON LA SESIÓN ABIERTA",
            _listaDispositivos,
            _cerrarOtros);
        _tarjetaDispositivos.IsVisible = false;

        var cabeceraHistorial = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        cabeceraHistorial.Add(new Label { Text = "Historial", FontSize = 18, TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center }, 0);
        cabeceraHistorial.Add(_actualizar, 1);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 20, 20, 28),
                Spacing = 14,
                Children =
                {
                    new Label
                    {
                        Text = "Crea tu cuenta, paga la licencia y mira qué impresoras tienes disponibles: las de tu PC o las que te comparta otra cuenta.",
                        FontSize = 12,
                        TextColor = Color.FromArgb("#A7B0BC"),
                    },
                    Tarjeta("CUENTA", _bloqueEntrada, _bloqueSesion),
                    _estado,
                    _tarjetaImpresoras,
                    _tarjetaEnviar,
                    _tarjetaDispositivos,
                    new BoxView { HeightRequest = 1, Color = Color.FromArgb("#1B2128") },
                    cabeceraHistorial,
                    _resumenHistorial,
                    _historial,
                },
            },
        };

        _ = RestaurarAsync();
    }

    private static Border Tarjeta(string titulo, params View[] hijos)
    {
        var contenido = new VerticalStackLayout { Spacing = 10 };
        contenido.Add(new Label { Text = titulo, FontSize = 11, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#4CD137") });

        foreach (var hijo in hijos)
        {
            contenido.Add(hijo);
        }

        return new Border
        {
            BackgroundColor = Color.FromArgb("#161C24"),
            Stroke = Colors.Transparent,
            StrokeThickness = 0,
            Padding = 16,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
            Content = contenido,
        };
    }

    private static Grid Fila(string texto, View control)
    {
        var grid = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
        };

        grid.Add(new Label { Text = texto, TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center }, 0);
        grid.Add(control, 1);

        return grid;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        // El cliente es de esta página: al salir se libera.
        _cliente?.Dispose();
        _cliente = null;
        _servicio = null;
    }

    private async Task RestaurarAsync()
    {
        await _sesion.WaitAsync();
        try
        {
            var token = await SecureStorage.Default.GetAsync(Nube.ClaveToken);
            if (string.IsNullOrWhiteSpace(token))
            {
                _estado.Text = "Entra o crea una cuenta cuando quieras imprimir o pagar la licencia. El visor funciona sin cuenta.";
                return;
            }

            _estado.Text = "Continuando la sesión…";
            _cliente?.Dispose();
            _cliente = Nube.CrearCliente();
            var sesion = await _cliente.ResumeAsync(token, CancellationToken.None);
            await CompletarSesionAsync(sesion);
        }
        catch (Exception exception)
        {
            _cliente?.Dispose();
            _cliente = null;
            _estado.Text = $"No se pudo continuar la sesión: {exception.Message}";
        }
        finally
        {
            _sesion.Release();
        }
    }

    private async Task EntrarAsync()
    {
        if (!DatosRellenos())
        {
            return;
        }

        await _sesion.WaitAsync();
        try
        {
            _estado.Text = "Entrando…";
            _cliente?.Dispose();
            _cliente = Nube.CrearCliente();
            var sesion = await _cliente.SignInAsync(_correo.Text.Trim(), _clave.Text, CancellationToken.None);
            _clave.Text = string.Empty;
            await CompletarSesionAsync(sesion);
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo entrar: {exception.Message}";
        }
        finally
        {
            _sesion.Release();
        }
    }

    /// <summary>Crea la cuenta con el correo y la contraseña escritos arriba.</summary>
    private async Task CrearCuentaAsync()
    {
        if (!DatosRellenos())
        {
            return;
        }

        if (_clave.Text.Length < 6)
        {
            _estado.Text = "La contraseña necesita al menos 6 caracteres.";
            return;
        }

        await _sesion.WaitAsync();
        try
        {
            _estado.Text = "Creando la cuenta…";
            _cliente?.Dispose();
            _cliente = Nube.CrearCliente();
            var sesion = await _cliente.SignUpAsync(_correo.Text.Trim(), _clave.Text, CancellationToken.None);
            _clave.Text = string.Empty;

            if (sesion is null)
            {
                _estado.Text = $"Cuenta creada con {_correo.Text.Trim()}. Mira el correo y confírmala; después entra aquí.";
                _cliente.Dispose();
                _cliente = null;
                return;
            }

            await CompletarSesionAsync(sesion);
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo crear la cuenta: {exception.Message}";
        }
        finally
        {
            _sesion.Release();
        }
    }

    /// <summary>Pide el código por correo y deja poner una contraseña nueva.</summary>
    private async Task RecuperarClaveAsync()
    {
        var correo = await DisplayPromptAsync(
            "He olvidado la contraseña",
            "Escribe tu correo y te mando un código.",
            "Enviar",
            "Cancelar",
            "correo@ejemplo.com",
            120,
            Keyboard.Email,
            _correo.Text?.Trim() ?? string.Empty);

        if (string.IsNullOrWhiteSpace(correo))
        {
            return;
        }

        await _sesion.WaitAsync();
        SupabaseClient? cliente = null;
        try
        {
            _estado.Text = "Enviando el código…";
            cliente = Nube.CrearCliente();
            await cliente.RequestPasswordResetCodeAsync(correo.Trim(), CancellationToken.None);

            var codigo = await DisplayPromptAsync("Código del correo", "Escribe el código que acaba de llegar.", "Seguir", "Cancelar", "código", 20);
            if (string.IsNullOrWhiteSpace(codigo))
            {
                cliente.Dispose();
                cliente = null;
                return;
            }

            var sesion = await cliente.VerifyPasswordResetCodeAsync(correo.Trim(), codigo.Trim(), CancellationToken.None);

            var nueva = await DisplayPromptAsync("Contraseña nueva", "Escribe la nueva contraseña.", "Cambiar", "Cancelar", "contraseña nueva", 60);
            if (string.IsNullOrWhiteSpace(nueva))
            {
                cliente.Dispose();
                cliente = null;
                return;
            }

            await cliente.ChangePasswordAsync(nueva, CancellationToken.None);

            _cliente?.Dispose();
            _cliente = cliente;
            cliente = null;
            await CompletarSesionAsync(sesion);
            _estado.Text = "Contraseña cambiada. Ya estás dentro.";
        }
        catch (Exception exception)
        {
            cliente?.Dispose();
            _estado.Text = $"No se pudo recuperar la contraseña: {exception.Message}";
        }
        finally
        {
            _sesion.Release();
        }
    }

    private async Task CambiarClaveAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        var nueva = await DisplayPromptAsync("Contraseña nueva", "Escribe la contraseña nueva (mínimo 6 caracteres).", "Cambiar", "Cancelar", "contraseña nueva", 60);
        if (string.IsNullOrWhiteSpace(nueva))
        {
            return;
        }

        if (nueva.Length < 6)
        {
            _estado.Text = "La contraseña necesita al menos 6 caracteres.";
            return;
        }

        try
        {
            _estado.Text = "Cambiando la contraseña…";
            await _cliente.ChangePasswordAsync(nueva, CancellationToken.None);
            _estado.Text = "Contraseña cambiada.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo cambiar: {exception.Message}";
        }
    }

    /// <summary>Abre Stripe para pagar o renovar la licencia, con el plan que se elija.</summary>
    private async Task PagarAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        var opcion = await DisplayActionSheetAsync(
            "¿Qué plan quieres?",
            "Cancelar",
            null,
            "Puntos · 1,99 $ al mes",
            "Ilimitado · 3,99 $ al mes");

        var plan = opcion switch
        {
            "Puntos · 1,99 $ al mes" => "puntos_100_mes",
            "Ilimitado · 3,99 $ al mes" => "ilimitado_mes",
            _ => null,
        };

        if (plan is null)
        {
            return;
        }

        try
        {
            _estado.Text = "Abriendo la página de pago…";
            await Nube.AbrirStripeAsync(_cliente, "checkout", new { plan, origin = "https://pidf.app" });
            _estado.Text = "Termina el pago en el navegador y vuelve: el plan se actualiza al entrar.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir el pago: {exception.Message}";
        }
    }

    /// <summary>Panel de Stripe para cambiar la tarjeta, cambiar de plan o cancelar.</summary>
    private async Task SuscripcionAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        try
        {
            _estado.Text = "Abriendo la gestión de la suscripción…";
            await Nube.AbrirStripeAsync(_cliente, "portal", new { origin = "https://pidf.app" });
            _estado.Text = "Gestiona la suscripción en el navegador.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir la gestión: {exception.Message}";
        }
    }

    private bool DatosRellenos()
    {
        if (!string.IsNullOrWhiteSpace(_correo.Text) && !string.IsNullOrWhiteSpace(_clave.Text))
        {
            return true;
        }

        _estado.Text = "Escribe el correo y la contraseña.";
        return false;
    }

    private async Task CompletarSesionAsync(CloudSession sesion)
    {
        if (_cliente is null)
        {
            return;
        }

        await SecureStorage.Default.SetAsync(Nube.ClaveToken, sesion.RefreshToken);

        _servicio = await Nube.ServicioAsync(_cliente, CancellationToken.None);

        _email.Text = sesion.Email;
        _bloqueEntrada.IsVisible = false;
        _bloqueSesion.IsVisible = true;
        _tarjetaImpresoras.IsVisible = true;
        _tarjetaEnviar.IsVisible = true;
        _tarjetaDispositivos.IsVisible = true;

        if (!await Nube.RegistrarDispositivoAsync(_cliente, CancellationToken.None))
        {
            await SalirAsync();
            _estado.Text = "La sesión de este teléfono se cerró desde otro equipo. Entra de nuevo para continuar.";
            return;
        }

        await CargarPlanAsync();
        await CargarDispositivosAsync();
        await CargarImpresorasAsync();
        await RefrescarHistorialAsync();
    }

    private async Task CargarPlanAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        try
        {
            var (plan, puntos) = await Nube.PlanAsync(_cliente);
            _plan.Text = plan;
            _puntos.Text = puntos;
            _pagar.Text = plan == "Plan gratuito" ? "Pagar la licencia" : "Renovar la licencia";
        }
        catch (Exception exception)
        {
            _plan.Text = "Plan gratuito";
            _puntos.Text = $"No se pudo leer el plan: {exception.Message}";
        }
    }

    /// <summary>Vuelve a pedir las impresoras: las de tu cuenta y las compartidas.</summary>
    private async Task<IReadOnlyList<Nube.ImpresoraDisponible>> CargarImpresorasAsync()
    {
        if (_cliente is null)
        {
            return [];
        }

        try
        {
            var disponibles = await Nube.ImpresorasAsync(_cliente, CancellationToken.None);

            _impresoras.Items.Clear();
            _listaImpresoras.Clear();
            _disponibles.Clear();

            foreach (var disponible in disponibles)
            {
                _disponibles.Add(disponible);
                _impresoras.Items.Add(disponible.Impresora.Name);
                _listaImpresoras.Add(new Label
                {
                    Text = disponible.Impresora.IsLabelPrinter
                        ? $"• {disponible.Impresora.Name} (etiquetas)"
                        : $"• {disponible.Impresora.Name}",
                    TextColor = Colors.White,
                    FontSize = 13,
                });
            }

            if (disponibles.Count == 0)
            {
                _listaImpresoras.Add(new Label
                {
                    Text = "Todavía no hay ninguna. Enciende el PC con πDF y comparte una impresora desde la app de Windows, o pide que te la compartan desde otra cuenta.",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#A7B0BC"),
                });

                _estado.Text = "No hay impresoras disponibles en tu cuenta.";
            }
            else
            {
                _impresoras.SelectedIndex = 0;
                _estado.Text = disponibles.Count == 1
                    ? "1 impresora disponible."
                    : string.Create(CultureInfo.CurrentCulture, $"{disponibles.Count} impresoras disponibles.");
            }

            return disponibles;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo leer la lista de impresoras: {exception.Message}";
            return [];
        }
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
            BackgroundColor = Color.FromArgb("#232B36"),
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

            var ruta = System.IO.Path.Combine(FileSystem.CacheDirectory, trabajo.FileName);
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
        if (_cliente is null)
        {
            return;
        }

        if (_impresoras.Items.Count == 0)
        {
            _estado.Text = "No hay impresoras disponibles en tu cuenta. Enciende el PC con πDF o pide que te compartan una.";
            return;
        }

        if (_impresoras.SelectedIndex < 0 || _impresoras.SelectedIndex >= _disponibles.Count)
        {
            _estado.Text = "Elige una impresora.";
            return;
        }

        var elegida = _disponibles[_impresoras.SelectedIndex];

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
                aEnviar.AddRange(await Task.Run(() => Nube.RecortarEtiquetas(archivo.FileName, bytes)));
            }

            if (aEnviar.Count == 0)
            {
                aEnviar.Add((archivo.FileName, bytes));
            }

            _estado.Text = "Enviando a la nube…";

            foreach (var (nombre, contenido) in aEnviar)
            {
                await elegida.Servicio.SendAsync(
                    nombre,
                    contenido,
                    new SendToPrinterOptions
                    {
                        IsLabel = etiqueta,
                        PaperSize = etiqueta ? "4x6" : null,
                        PrinterName = elegida.Impresora.Name,
                        PrinterId = elegida.Impresora.Id,
                    },
                    CancellationToken.None);
            }

            _estado.Text = aEnviar.Count > 1
                ? $"Enviadas {aEnviar.Count} etiquetas 4×6. Se imprimirán en «{elegida.Impresora.Name}»."
                : $"Enviado. Se imprimirá en «{elegida.Impresora.Name}» en cuanto el PC pueda.";
            await RefrescarHistorialAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo enviar: {exception.Message}";
        }
    }

    /// <summary>Equipos con la sesión abierta y cierre de los demás.</summary>
    private async Task CargarDispositivosAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        try
        {
            var dispositivos = await Nube.DispositivosAsync(_cliente, CancellationToken.None);

            _listaDispositivos.Clear();

            foreach (var dispositivo in dispositivos)
            {
                var nombre = dispositivo.EsEste
                    ? $"{dispositivo.Nombre} (este teléfono)"
                    : dispositivo.Nombre;

                var detalle = dispositivo.Revocado
                    ? "sesión cerrada"
                    : dispositivo.Visto is { } visto
                        ? $"última conexión {visto.ToLocalTime():g}"
                        : "sin conexión registrada";

                var fila = new VerticalStackLayout { Spacing = 2 };
                fila.Add(new Label { Text = nombre, TextColor = Colors.White, FontSize = 14 });
                fila.Add(new Label
                {
                    Text = $"{dispositivo.Plataforma} · {detalle}",
                    TextColor = Color.FromArgb("#A7B0BC"),
                    FontSize = 11,
                });

                if (!dispositivo.Revocado && !dispositivo.EsEste && dispositivo.Id != Guid.Empty)
                {
                    var boton = new Button
                    {
                        Text = "Cerrar la sesión",
                        FontSize = 11,
                        Padding = new Thickness(10, 2),
                        BackgroundColor = Color.FromArgb("#2A1F22"),
                        TextColor = Colors.White,
                        HorizontalOptions = LayoutOptions.Start,
                    };

                    var id = dispositivo.Id.ToString();
                    boton.Clicked += async (_, _) => await CerrarSesionAsync(id);

                    fila.Add(boton);
                }

                _listaDispositivos.Add(fila);
            }

            if (dispositivos.Count == 0)
            {
                _listaDispositivos.Add(new Label
                {
                    Text = "Todavía no hay equipos registrados en esta cuenta.",
                    FontSize = 12,
                    TextColor = Color.FromArgb("#A7B0BC"),
                });
            }

            _cerrarOtros.IsVisible = dispositivos.Count > 1;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo leer la lista de equipos: {exception.Message}";
        }
    }

    private async Task CerrarSesionAsync(string id)
    {
        if (_cliente is null)
        {
            return;
        }

        try
        {
            await Nube.RevocarSesionesAsync(_cliente, new { action = "device", id }, CancellationToken.None);
            _estado.Text = "Sesión cerrada en ese equipo.";
            await CargarDispositivosAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo cerrar esa sesión: {exception.Message}";
        }
    }

    private async Task CerrarOtrasSesionesAsync()
    {
        if (_cliente is null)
        {
            return;
        }

        var confirmar = await DisplayAlertAsync(
            "Cerrar las demás sesiones",
            "Se cerrará la sesión en todos los equipos menos en este teléfono. ¿Seguir?",
            "Cerrar las demás",
            "Cancelar");

        if (!confirmar)
        {
            return;
        }

        try
        {
            await Nube.RevocarSesionesAsync(
                _cliente,
                new { action = "others", key = Nube.ClaveDeEsteEquipo() },
                CancellationToken.None);

            _estado.Text = "Se cerró la sesión en los demás equipos.";
            await CargarDispositivosAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudieron cerrar: {exception.Message}";
        }
    }

    private async Task SalirAsync()
    {
        SecureStorage.Default.Remove(Nube.ClaveToken);
        _cliente?.Dispose();
        _cliente = null;
        _servicio = null;

        _bloqueEntrada.IsVisible = true;
        _bloqueSesion.IsVisible = false;
        _impresoras.Items.Clear();
        _impresoras.SelectedIndex = -1;
        _listaImpresoras.Clear();
        _disponibles.Clear();
        _historial.Clear();
        _listaDispositivos.Clear();
        _resumenHistorial.Text = string.Empty;
        _email.Text = string.Empty;
        _tarjetaImpresoras.IsVisible = false;
        _tarjetaEnviar.IsVisible = false;
        _tarjetaDispositivos.IsVisible = false;

        _estado.Text = "Sesión cerrada.";

        await Task.CompletedTask;
    }
}
