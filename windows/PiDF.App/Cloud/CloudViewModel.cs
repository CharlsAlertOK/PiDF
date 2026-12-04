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
public sealed class CloudPrinterItem(CloudPrinter printer)
{
    public CloudPrinter Printer { get; } = printer;

    public string Name => Printer.Name;

    public string Detail => Printer.IsLabelPrinter
        ? $"Etiquetas{(Printer.LabelSize is { Length: > 0 } size ? $" · {size}" : string.Empty)}"
        : "Documentos";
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
        if (!IsServerRunning)
        {
            StartServer();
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

        _transport = new SupabasePrintTransport(_client!, deviceId);
        _service = new CloudPrintService(_client!, account.Id);

        IsSignedIn = true;
        AccountText = session.Email;
        Status = "Sesión iniciada.";

        _settings.CloudUrl = CloudUrl.Trim();
        _settings.CloudAnonKey = AnonKey.Trim();
        _settings.CloudEmail = session.Email;
        _settings.CloudRefreshToken = session.RefreshToken;
        _settings.Save();

        await PublishPrintersAsync(account.Id, cancellationToken);
        await RefreshAsync();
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

    [RelayCommand]
    private void SignOut()
    {
        StopServer();
        ForgetSession();
        Status = "Sesión cerrada.";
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

            var printers = await _service.GetPrintersAsync(CancellationToken.None);
            Printers.Clear();
            foreach (var printer in printers)
            {
                Printers.Add(new CloudPrinterItem(printer));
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

    [RelayCommand]
    private async Task DeleteAsync(CloudJobItem? item)
    {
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

        StartServer();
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

    private async Task<Guid> RegisterDeviceAsync(CancellationToken cancellationToken)
    {
        var result = await _client!.RpcAsync(
            "register_device",
            new { p_name = Environment.MachineName, p_platform = "windows" },
            cancellationToken).ConfigureAwait(true);

        var text = result.ValueKind switch
        {
            JsonValueKind.String => result.GetString(),
            JsonValueKind.Object when result.TryGetProperty("register_device", out var value) => value.GetString(),
            _ => null,
        };

        return Guid.TryParse(text, out var id) ? id : Guid.Empty;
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
