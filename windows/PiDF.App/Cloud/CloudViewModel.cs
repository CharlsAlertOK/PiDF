using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PiDF.App.Settings;
using PiDF.Cloud;
using PiDF.Labels;
using PiDF.Printing;

namespace PiDF.App.Cloud;

/// <summary>Trabajo del historial, listo para mostrar.</summary>
public sealed record CloudJobItem(PrintJob Job)
{
    public string Title => Job.FileName;

    public string Subtitle => string.Create(
        CultureInfo.CurrentCulture,
        $"{Job.CreatedAt.ToLocalTime():g} · {Job.CreatedByEmail ?? "tú"} · {SizeText}");

    public string StatusText => JobPolicy.Describe(Job);

    public string SizeText => Job.SizeBytes < 1024 * 1024
        ? string.Create(CultureInfo.CurrentCulture, $"{Job.SizeBytes / 1024.0:0} KB")
        : string.Create(CultureInfo.CurrentCulture, $"{Job.SizeBytes / (1024.0 * 1024.0):0.#} MB");
}

/// <summary>Impresora publicada en la cuenta.</summary>
public sealed partial class CloudPrinterItem(CloudPrinter printer) : ObservableObject
{
    public CloudPrinter Printer { get; } = printer;

    public string Name => Printer.Name;

    /// <summary>Nombre con el que el usuario la conoce, si le puso uno.</summary>
    [ObservableProperty]
    private string? _alias;

    /// <summary>Nombre que se muestra en la lista.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? Name : Alias;

    partial void OnAliasChanged(string? value) => OnPropertyChanged(nameof(DisplayName));

    public string Detail => Printer.IsLabelPrinter
        ? $"Etiquetas{(Printer.LabelSize is { Length: > 0 } size ? $" · {size}" : string.Empty)}"
        : "Documentos";

    /// <summary>Personas con las que se puede compartir (todas menos yo).</summary>
    public ObservableCollection<PrinterShareItem> Shares { get; } = [];

    /// <summary>Solo el dueño puede repartir sus impresoras.</summary>
    [ObservableProperty]
    private bool _canShare;
}

/// <summary>Casilla de una persona para una impresora concreta.</summary>
public sealed partial class PrinterShareItem : ObservableObject
{
    private bool _cargando;

    public required Guid PrinterId { get; init; }

    public required Guid UserId { get; init; }

    public required string Email { get; init; }

    [ObservableProperty]
    private bool _isShared;

    /// <summary>Se llama cuando el usuario cambia la casilla (no al cargar).</summary>
    public Func<PrinterShareItem, bool, Task>? Changed { get; set; }

    partial void OnIsSharedChanged(bool value)
    {
        if (_cargando)
        {
            return;
        }

        _ = Changed?.Invoke(this, value);
    }

    /// <summary>Marca la casilla sin disparar la llamada al servidor.</summary>
    public void SetSilently(bool value)
    {
        _cargando = true;
        IsShared = value;
        _cargando = false;
    }
}

/// <summary>Persona de la cuenta, lista para mostrar.</summary>
public sealed record CloudMemberItem(CloudMember Member)
{
    public string Email => Member.IsMe ? $"{Member.Email} (tú)" : Member.Email;

    public string RoleText => Member.RoleText;

    public bool CanRemove => !Member.IsMe && !Member.IsOwner;
}

/// <summary>
/// Ventana de la nube: configurar la conexión, iniciar sesión, activar el servidor de
/// impresión y revisar el historial.
/// </summary>
public sealed partial class CloudViewModel : ObservableObject, IDisposable
{
    private readonly AppSettings _settings;
    private SupabaseClient? _client;
    private CloudPrintService? _service;
    private SupabasePrintTransport? _transport;
    private PrintQueueAgent? _agent;
    private CancellationTokenSource? _serverLoop;
    private string? _resetEmail;
    private bool _resuming;
    private bool _cargandoCuentas;

    public CloudViewModel(AppSettings settings)
    {
        _settings = settings;

        CloudUrl = settings.CloudUrl ?? string.Empty;
        AnonKey = settings.CloudAnonKey ?? string.Empty;
        Email = settings.CloudEmail ?? string.Empty;
        DeleteAfterPrinting = settings.CloudDeleteAfterPrinting;
        Status = "Configura la dirección del proyecto y la clave pública de Supabase.";
    }

    public ObservableCollection<CloudJobItem> Jobs { get; } = [];

    public ObservableCollection<CloudPrinterItem> Printers { get; } = [];

    /// <summary>Personas de la cuenta.</summary>
    public ObservableCollection<CloudMemberItem> Members { get; } = [];

    /// <summary>Cuentas a las que puedo enviar: la mía y las que me comparten.</summary>
    public ObservableCollection<CloudAccountInfo> Accounts { get; } = [];

    /// <summary>Cliente autenticado, para que la ventana de la cuenta consulte saldo y equipos.</summary>
    public SupabaseClient? Client => _client;

    private AccountViewModel? _account;

    /// <summary>
    /// Plan, puntos, equipos y compra. Se crea la primera vez que la ventana lo necesita y
    /// comparte este mismo modelo, así el estado de sesión siempre coincide.
    /// </summary>
    public AccountViewModel Account => _account ??= new AccountViewModel(this);

    /// <summary>Clave propia de este equipo, para saber cuál es en la lista.</summary>
    public string DeviceKey => _settings.CloudDeviceKey ?? string.Empty;

    public string ProjectUrl => CloudUrl;

    public string ProjectKey => AnonKey;

    [ObservableProperty]
    private CloudAccountInfo? _selectedAccount;

    [ObservableProperty]
    private bool _hasMultipleAccounts;

    [ObservableProperty]
    private string _inviteEmail = string.Empty;

    [ObservableProperty]
    private string _memberStatus = string.Empty;

    /// <summary>
    /// Arrancar πDF con Windows (arranca en la bandeja). Se consulta el registro para que
    /// el estado mostrado sea siempre el real, aunque se cambie desde fuera.
    /// </summary>
    public bool StartWithWindows
    {
        get => Shell.StartupRegistration.IsEnabled();
        set
        {
            if (value == Shell.StartupRegistration.IsEnabled())
            {
                return;
            }

            Shell.StartupRegistration.Set(value);
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    private string _cloudUrl;

    [ObservableProperty]
    private string _anonKey;

    [ObservableProperty]
    private string _email;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _resetCode = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private bool _isResetMode;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isSignedIn;

    [ObservableProperty]
    private bool _isServerRunning;

    [ObservableProperty]
    private bool _hasProblem;

    [ObservableProperty]
    private bool _deleteAfterPrinting;

    [ObservableProperty]
    private string _status;

    [ObservableProperty]
    private string _accountText = string.Empty;

    [ObservableProperty]
    private string _serverText = "Servidor de impresión detenido.";

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (!TryCreateClient(out var error))
        {
            Status = error;
            return;
        }

        IsBusy = true;
        try
        {
            var session = await _client!.SignInAsync(Email.Trim(), Password, CancellationToken.None);
            Password = string.Empty;

            await CompleteSignInAsync(session, CancellationToken.None);
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo entrar: {exception.Message}";
        }
        catch (Exception exception)
        {
            Status = $"No se pudo completar el inicio de sesión: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Al abrir la ventana se continúa la sesión guardada. Si el token ya no vale, se
    /// pide la contraseña sin dar un error alarmante.
    /// </summary>
    public async Task ResumeSessionAsync()
    {
        if (_resuming
            || IsSignedIn
            || string.IsNullOrWhiteSpace(Email)
            || string.IsNullOrWhiteSpace(_settings.CloudRefreshToken)
            || !TryCreateClient(out _))
        {
            return;
        }

        _resuming = true;
        IsBusy = true;
        try
        {
            var session = await _client!.ResumeAsync(_settings.CloudRefreshToken, CancellationToken.None);
            await CompleteSignInAsync(session, CancellationToken.None);
            HasProblem = false;
            Status = $"Sesión restaurada · {Jobs.Count} trabajo(s) en el historial.";
        }
        catch (CloudException)
        {
            ForgetSession();
            Status = "Escribe tu contraseña para entrar.";
        }
        catch (Exception exception)
        {
            Status = $"No se pudo continuar la sesión: {exception.Message}";
        }
        finally
        {
            _resuming = false;
            IsBusy = false;
        }
    }

    /// <summary>
    /// Arranque automático: si el usuario dejó el servidor encendido, se restaura la
    /// sesión y se vuelve a encender solo. Lo llama la ventana principal al abrirse.
    /// </summary>
    public async Task StartAutomaticallyAsync()
    {
        if (!_settings.CloudServerEnabled)
        {
            return;
        }

        await ResumeSessionAsync();

        if (IsSignedIn)
        {
            StartServerIfNeeded();
        }
    }

    /// <summary>Enciende el servidor si no lo está (bandeja, arranque automático).</summary>
    public void StartServerIfNeeded()
    {
        if (IsServerRunning)
        {
            return;
        }

        try
        {
            StartServer();
        }
        catch (Exception exception)
        {
            // Sin la librería de impresión no hay servidor, pero la app sigue viva.
            ServerText = $"No se pudo arrancar el servidor: {exception.Message}";
            Status = ServerText;
            HasProblem = true;
        }
    }

    /// <summary>Apaga el servidor si está encendido.</summary>
    public void StopServerIfRunning()
    {
        if (IsServerRunning)
        {
            StopServer();
        }
    }

    private async Task CompleteSignInAsync(CloudSession session, CancellationToken cancellationToken)
    {
        var account = await CloudAccounts.EnsureAsync(_client!, cancellationToken);
        var deviceId = await RegisterDeviceAsync(cancellationToken);
        var cuentas = await CloudAccounts.ListAsync(_client!, cancellationToken);

        _transport = new SupabasePrintTransport(_client!, deviceId);

        Accounts.Clear();
        foreach (var cuenta in cuentas)
        {
            Accounts.Add(cuenta);
        }

        HasMultipleAccounts = Accounts.Count > 1;

        // Se empieza siempre por la cuenta propia; las compartidas se eligen a mano.
        var propia = Accounts.FirstOrDefault(cuenta => cuenta.IsMine) ?? Accounts.FirstOrDefault();

        _cargandoCuentas = true;
        SelectedAccount = propia;
        _cargandoCuentas = false;

        _service = new CloudPrintService(_client!, propia?.Id ?? account.Id);

        IsSignedIn = true;
        AccountText = session.Email;
        Status = "Sesión iniciada.";

        _settings.CloudUrl = CloudUrl.Trim();
        _settings.CloudAnonKey = AnonKey.Trim();
        _settings.CloudEmail = session.Email;
        _settings.CloudRefreshToken = session.RefreshToken;
        _settings.Save();

        await PublishPrintersSafelyAsync(propia?.Id ?? account.Id, cancellationToken);
        await RefreshAsync();
    }

    /// <summary>
    /// Publica las impresoras del equipo, pero sin que un fallo de la librería de
    /// impresión (por ejemplo, si el sistema la bloquea) impida usar la nube.
    /// </summary>
    private async Task PublishPrintersSafelyAsync(Guid accountId, CancellationToken cancellationToken)
    {
        try
        {
            await PublishPrintersAsync(accountId, cancellationToken);
        }
        catch (Exception exception)
        {
            Status = $"Nube lista, pero no se pudieron leer las impresoras: {exception.Message}";
        }
    }

    private void ForgetSession()
    {
        _client?.SignOut();
        _service = null;
        _transport = null;
        IsSignedIn = false;
        AccountText = string.Empty;
        Jobs.Clear();
        Printers.Clear();
        Members.Clear();
        Accounts.Clear();
        HasMultipleAccounts = false;
        _cargandoCuentas = true;
        SelectedAccount = null;
        _cargandoCuentas = false;
        _settings.CloudRefreshToken = null;
        _settings.Save();
    }

    [RelayCommand]
    private async Task SignUpAsync()
    {
        if (!TryCreateClient(out var error))
        {
            Status = error;
            return;
        }

        if (Password.Length < 8)
        {
            Status = "La contraseña debe tener al menos 8 caracteres.";
            return;
        }

        IsBusy = true;
        try
        {
            var session = await _client!.SignUpAsync(Email.Trim(), Password, CancellationToken.None);
            Password = string.Empty;

            Status = session is null
                ? "Cuenta creada. Revisa tu correo y confirma la dirección antes de entrar."
                : "Cuenta creada y sesión iniciada.";
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo crear la cuenta: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Pone un nombre a una impresora para reconocerla de un vistazo en la nube. El nombre es
    /// de este equipo: se usa en las listas y en los avisos.
    /// </summary>
    [RelayCommand]
    private void RenamePrinter(CloudPrinterItem? item)
    {
        if (item is null)
        {
            return;
        }

        var dialogo = new Views.TextPromptDialog(
            "Nombre de la impresora",
            "¿Cómo quieres llamarla? Por ejemplo «Etiquetas del almacén».",
            item.DisplayName)
        {
            Owner = System.Windows.Application.Current?.MainWindow,
        };

        if (dialogo.ShowDialog() != true)
        {
            return;
        }

        var elegido = dialogo.Text;
        item.Alias = string.Equals(elegido, item.Name, StringComparison.OrdinalIgnoreCase) ? null : elegido;

        _settings.StorePrinterName(item.Name, item.Alias);
        Status = $"«{item.Name}» se llamará «{item.DisplayName}».";
    }

    [RelayCommand]
    private void SignOut()
    {
        StopServer();
        ForgetSession();
        Status = "Sesión cerrada.";
    }

    /// <summary>Cierra la sesión en este equipo. Lo usa la ventana de la cuenta.</summary>
    public Task SignOutAsync()
    {
        SignOut();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task RequestResetAsync()
    {
        if (!TryCreateClient(out var error))
        {
            Status = error;
            return;
        }

        if (string.IsNullOrWhiteSpace(Email))
        {
            Status = "Escribe tu correo para enviarte el código.";
            return;
        }

        IsBusy = true;
        try
        {
            await _client!.RequestPasswordResetCodeAsync(Email.Trim(), CancellationToken.None);
            _resetEmail = Email.Trim();
            IsResetMode = true;
            Status = "Te hemos enviado un código al correo. Escríbelo junto con la contraseña nueva.";
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo enviar el código: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ConfirmResetAsync()
    {
        if (!TryCreateClient(out var error))
        {
            Status = error;
            return;
        }

        if (_resetEmail is null || ResetCode.Trim().Length == 0 || NewPassword.Length < 8)
        {
            Status = "Necesitas el código del correo y una contraseña de al menos 8 caracteres.";
            return;
        }

        IsBusy = true;
        try
        {
            await _client!.VerifyPasswordResetCodeAsync(_resetEmail, ResetCode.Trim(), CancellationToken.None);
            await _client.ChangePasswordAsync(NewPassword, CancellationToken.None);

            ResetCode = string.Empty;
            NewPassword = string.Empty;
            IsResetMode = false;
            Status = "Contraseña cambiada. Ya puedes iniciar sesión.";
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo cambiar la contraseña: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (_service is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var jobs = await _service.GetHistoryAsync(100, CancellationToken.None);
            Jobs.Clear();
            foreach (var job in jobs)
            {
                Jobs.Add(new CloudJobItem(job));
            }

            var miembros = await _service.GetMembersAsync(CancellationToken.None);
            Members.Clear();
            foreach (var miembro in miembros)
            {
                Members.Add(new CloudMemberItem(miembro));
            }

            var printers = await _service.GetPrintersAsync(CancellationToken.None);
            Printers.Clear();
            var invitados = miembros.Where(m => !m.IsMe).ToList();

            foreach (var printer in printers)
            {
                var item = new CloudPrinterItem(printer)
                {
                    CanShare = invitados.Count > 0,
                    Alias = _settings.PrinterNames.TryGetValue(printer.Name, out var alias) ? alias : null,
                };

                var compartidas = invitados.Count > 0
                    ? await _service.GetPrinterSharesAsync(printer.Id, CancellationToken.None)
                    : [];

                foreach (var invitado in invitados)
                {
                    var casilla = new PrinterShareItem
                    {
                        PrinterId = printer.Id,
                        UserId = invitado.UserId,
                        Email = invitado.Email,
                    };

                    casilla.SetSilently(compartidas.Contains(invitado.UserId));
                    casilla.Changed = CambiarComparticionAsync;
                    item.Shares.Add(casilla);
                }

                Printers.Add(item);
            }

            Status = $"{Jobs.Count} trabajo(s) en el historial.";
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo actualizar: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CambiarComparticionAsync(PrinterShareItem casilla, bool compartida)
    {
        if (_service is null)
        {
            return;
        }

        try
        {
            await _service
                .SetPrinterShareAsync(casilla.PrinterId, casilla.UserId, compartida, CancellationToken.None);

            Status = compartida
                ? $"Impresora compartida con {casilla.Email}."
                : $"Ya no se comparte con {casilla.Email}.";
        }
        catch (CloudException exception)
        {
            casilla.SetSilently(!compartida);
            Status = $"No se pudo cambiar: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task InviteAsync()
    {
        if (_service is null)
        {
            MemberStatus = "Inicia sesión primero.";
            return;
        }

        if (string.IsNullOrWhiteSpace(InviteEmail))
        {
            MemberStatus = "Escribe el correo de la persona.";
            return;
        }

        try
        {
            var resultado = await _service.InviteAsync(InviteEmail, CancellationToken.None);
            MemberStatus = resultado == "member"
                ? "Persona añadida a la cuenta."
                : "Invitación guardada: entrará cuando cree la cuenta con ese correo.";

            InviteEmail = string.Empty;
            await RefreshAsync();
        }
        catch (CloudException exception)
        {
            MemberStatus = exception.Message;
        }
    }

    [RelayCommand]
    private async Task RemoveMemberAsync(CloudMemberItem? item)
    {
        if (item is null || _service is null)
        {
            return;
        }

        try
        {
            await _service.RemoveMemberAsync(item.Member.UserId, CancellationToken.None);
            MemberStatus = "Persona quitada de la cuenta.";
            await RefreshAsync();
        }
        catch (CloudException exception)
        {
            MemberStatus = exception.Message;
        }
    }

    partial void OnSelectedAccountChanged(CloudAccountInfo? value)
    {
        if (_cargandoCuentas || value is null || _client is null)
        {
            return;
        }

        // Al cambiar de cuenta cambian las impresoras y el historial.
        _service = new CloudPrintService(_client, value.Id);
        _ = RefreshAsync();
    }

    [RelayCommand]
    private async Task DownloadAsync(CloudJobItem? item)
    {
        if (item is null || _client is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Guardar el documento",
            FileName = item.Job.FileName,
            Filter = "Documento PDF (*.pdf)|*.pdf",
            AddExtension = true,
            DefaultExt = ".pdf",
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var content = await _client.DownloadFileAsync(
                CloudPrintService.BucketName,
                item.Job.StoragePath,
                CancellationToken.None);

            await File.WriteAllBytesAsync(dialog.FileName, content);
            Status = $"Guardado en {dialog.FileName}";
        }
        catch (Exception exception) when (exception is CloudException or IOException)
        {
            Status = $"No se pudo descargar: {exception.Message}";
        }
    }

    /// <summary>Muestra la traza de estados del trabajo, que la guarda la base de datos.</summary>
    [RelayCommand]
    private async Task ShowJobHistoryAsync(CloudJobItem? item)
    {
        if (item is null || _service is null)
        {
            return;
        }

        try
        {
            var events = await _service.GetJobEventsAsync(item.Job.Id, CancellationToken.None);

            var window = new PiDF.App.Views.JobHistoryWindow(
                item.Title,
                $"{item.Job.FileName} · enviado el {item.Job.CreatedAt.ToLocalTime():g}",
                events)
            {
                Owner = Application.Current?.MainWindow,
            };

            window.ShowDialog();
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo leer el historial: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(CloudJobItem? item)    {
        if (item is null || _service is null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"¿Borrar «{item.Title}» del historial y de la nube?",
            "Borrar trabajo",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await _service.DeleteAsync(item.Job, CancellationToken.None);
            Jobs.Remove(item);
            Status = "Trabajo borrado.";
        }
        catch (CloudException exception)
        {
            Status = $"No se pudo borrar: {exception.Message}";
        }
    }

    [RelayCommand]
    private void ToggleServer()
    {
        if (IsServerRunning)
        {
            StopServer();
            return;
        }

        StartServerIfNeeded();
    }

    private void StartServer()
    {
        if (_transport is null)
        {
            Status = "Inicia sesión antes de activar el servidor.";
            return;
        }

        _serverLoop = new CancellationTokenSource();
        _agent = new PrintQueueAgent(_transport, new WindowsJobPrinter(), TimeSpan.FromSeconds(5))
        {
            DeleteAfterPrinting = DeleteAfterPrinting,
        };

        _agent.JobPrinted += (_, result) => Report(
            $"Impreso: {result.Job?.FileName}",
            $"Impreso {result.Job?.FileName}.");

        _agent.JobRetried += (_, result) => Report(
            $"Pendiente: {result.Job?.FileName}",
            $"No se pudo imprimir {result.Job?.FileName}: {result.Error}. Queda pendiente.");

        _agent.Problem += OnServerProblem;

        _ = _agent.RunAsync(_serverLoop.Token);
        IsServerRunning = true;
        HasProblem = false;
        ServerText = "Servidor de impresión activo: los trabajos se imprimen en cuanto llegan.";
        _settings.CloudServerEnabled = true;
        _settings.Save();
    }

    private void StopServer()
    {
        _serverLoop?.Cancel();
        _serverLoop?.Dispose();
        _serverLoop = null;
        _agent = null;
        IsServerRunning = false;
        ServerText = "Servidor de impresión detenido.";
        _settings.CloudServerEnabled = false;
        _settings.Save();
    }

    private void Report(string status, string server)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            Status = status;
            ServerText = server;
        });
    }

    private bool TryCreateClient(out string error)
    {
        error = string.Empty;

        if (!Uri.TryCreate(CloudUrl.Trim(), UriKind.Absolute, out var uri))
        {
            error = "La dirección del proyecto no es válida (debe empezar por https://).";
            return false;
        }

        if (AnonKey.Trim().Length < 20)
        {
            error = "Falta la clave pública (anon) del proyecto.";
            return false;
        }

        _client?.Dispose();
        _client = new SupabaseClient(new CloudOptions
        {
            Url = uri,
            AnonKey = AnonKey.Trim(),
            DeviceName = Environment.MachineName,
            Platform = "windows",
        });

        // Supabase rota el token de refresco en cada renovación: hay que guardar el nuevo
        // o la próxima vez la sesión ya no valdría.
        _client.SessionRefreshed += OnSessionRefreshed;

        return true;
    }

    private void OnSessionRefreshed(object? sender, CloudSession session)
    {
        _settings.CloudEmail = session.Email;
        _settings.CloudRefreshToken = session.RefreshToken;
        _settings.Save();
    }

    private void OnServerProblem(object? sender, string texto)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_client is { IsSignedIn: false })
            {
                StopServer();
                ForgetSession();
                Status = "La sesión ha caducado. Vuelve a iniciar sesión.";
                ServerText = "Servidor detenido: sin sesión.";
                return;
            }

            Status = $"Atención: {texto}";
            ServerText = $"Problema: {texto}";
            HasProblem = true;
        });
    }

    /// <summary>
    /// Da de alta este equipo y devuelve su identificador. Si alguien cerró su sesión
    /// desde otro sitio, se lanza un error para no dejar entrar al equipo.
    /// </summary>
    private async Task<Guid> RegisterDeviceAsync(CancellationToken cancellationToken)
    {
        var result = await _client!.RpcAsync(
            "register_device",
            new
            {
                p_key = EnsureDeviceKey(),
                p_name = Environment.MachineName,
                p_platform = "windows",
                p_version = typeof(CloudViewModel).Assembly.GetName().Version?.ToString(3) ?? "dev",
            },
            cancellationToken).ConfigureAwait(true);

        var row = result.ValueKind switch
        {
            JsonValueKind.Array when result.GetArrayLength() > 0 => result[0],
            JsonValueKind.Object when result.TryGetProperty("register_device", out var inner) => inner,
            _ => default,
        };

        if (row.ValueKind != JsonValueKind.Object)
        {
            return Guid.Empty;
        }

        if (row.TryGetProperty("revoked", out var revocado) && revocado.ValueKind == JsonValueKind.True)
        {
            throw new InvalidOperationException(
                "La sesión de este equipo se cerró desde otro dispositivo. Vuelve a entrar para continuar.");
        }

        return row.TryGetProperty("device_id", out var id) && Guid.TryParse(id.GetString(), out var guid)
            ? guid
            : Guid.Empty;
    }

    /// <summary>Clave propia y estable de este equipo, para poder cerrarle la sesión.</summary>
    private string EnsureDeviceKey()
    {
        if (!string.IsNullOrWhiteSpace(_settings.CloudDeviceKey))
        {
            return _settings.CloudDeviceKey;
        }

        _settings.CloudDeviceKey = Guid.NewGuid().ToString("n");
        _settings.Save();
        return _settings.CloudDeviceKey;
    }

    private async Task PublishPrintersAsync(Guid accountId, CancellationToken cancellationToken)
    {
        try
        {
            var printers = PrinterService.GetPrinters();
            var bindings = new List<PrinterBinding>(printers.Count);

            foreach (var printer in printers)
            {
                var isLabel = printer.SupportsLabels;
                bindings.Add(new PrinterBinding(printer.Name, isLabel, isLabel ? "4x6" : null));
            }

            if (bindings.Count == 0 || _transport is null)
            {
                return;
            }

            await _transport.PublishPrintersAsync(accountId, bindings, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception exception)
        {
            // Que no se puedan leer o publicar las impresoras no debe impedir usar la nube:
            // la sesión y el historial siguen funcionando.
            Status = $"No se pudieron publicar las impresoras: {exception.Message}";
        }
    }

    public void Dispose()
    {
        StopServer();
        _client?.Dispose();
    }
}

/// <summary>Imprime con la cola de Windows a tamaño exacto.</summary>
internal sealed class WindowsJobPrinter : IJobPrinter
{
    public Task PrintAsync(PrintJob job, byte[] content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(content);

        return Task.Run(
            () =>
            {
                // Un trabajo puede venir apuntando a una impresora que existe en la nube pero
                // no en este equipo (por ejemplo, si se publicó desde otro PC). Mejor decirlo
                // claro que dejar que falle con un error de Windows indescifrable.
                if (!string.IsNullOrWhiteSpace(job.PrinterName))
                {
                    var disponibles = PrinterService.GetPrinters();
                    var existe = disponibles.Any(p =>
                        string.Equals(p.Name, job.PrinterName, StringComparison.OrdinalIgnoreCase));

                    if (!existe)
                    {
                        var nombres = string.Join(", ", disponibles.Select(p => p.Name));
                        throw new InvalidOperationException(
                            $"La impresora «{job.PrinterName}» no existe en este equipo. " +
                            $"Disponibles: {(nombres.Length > 0 ? nombres : "ninguna")}. " +
                            "Borra el trabajo y vuelve a enviarlo eligiendo otra.");
                    }
                }

                var result = PdfPrinter.Print(
                    content,
                    new PrintOptions
                    {
                        PrinterName = job.PrinterName,
                        LabelSize = job.IsLabel ? LabelSize.FourBySix : null,
                        Copies = job.Copies,
                        DocumentName = job.FileName,
                        AutoRotate = true,
                    });

                if (!result.Success)
                {
                    throw new InvalidOperationException(result.Message);
                }
            },
            cancellationToken);
    }
}
