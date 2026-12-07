using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PiDF.Cloud;

namespace PiDF.App.Cloud;

/// <summary>Un equipo con la cuenta abierta, tal como lo enseña la ventana de la cuenta.</summary>
public sealed class AccountDeviceItem
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string Platform { get; init; }

    public required DateTimeOffset? LastSeen { get; init; }

    public required bool Revoked { get; init; }

    public required bool IsCurrent { get; init; }

    public string Title => string.IsNullOrWhiteSpace(Name) ? "Equipo sin nombre" : Name;

    public string Detail
    {
        get
        {
            var plataforma = string.IsNullOrWhiteSpace(Platform) ? "desconocido" : Platform;
            var visto = LastSeen is null
                ? "sin conexión registrada"
                : $"visto {LastSeen.Value.ToLocalTime():g}";
            var yo = IsCurrent ? " · este equipo" : string.Empty;
            return $"{plataforma} · {visto}{yo}";
        }
    }

    public string StateText => Revoked ? "Sesión cerrada" : "Abierta";

    public bool CanRevoke => !Revoked && !IsCurrent;
}

/// <summary>
/// Ventana «Cuenta»: entrar o crear la cuenta, ver el plan y los puntos, los equipos con la
/// sesión abierta y las impresoras compartidas. Todo lo que ya sabe hacer la nube (entrar,
/// compartir, invitar) se delega en <see cref="CloudViewModel"/>, para no tener dos versiones
/// de la misma lógica.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly string _deviceKey;

    public AccountViewModel(CloudViewModel cloud)
    {
        Cloud = cloud;
        _deviceKey = cloud.DeviceKey;

        Cloud.PropertyChanged += OnCloudPropertyChanged;
    }

    /// <summary>Estado de la nube: sesión, impresoras, equipos compartidos y miembros.</summary>
    public CloudViewModel Cloud { get; }

    public ObservableCollection<AccountDeviceItem> Devices { get; } = [];

    /// <summary>Inicial del correo, para el círculo de la cabecera.</summary>
    public string Initial => string.IsNullOrWhiteSpace(Cloud.Email) ? "π" : Cloud.Email[..1].ToUpperInvariant();

    /// <summary>Texto de la cabecera: el correo si hay sesión, o una invitación a entrar.</summary>
    public string SessionTitle => HasSession && !string.IsNullOrWhiteSpace(Cloud.Email)
        ? Cloud.Email
        : "Entra con tu cuenta de πDF";

    [ObservableProperty]
    private int _balance;

    [ObservableProperty]
    private string _planText = "Sin plan";

    [ObservableProperty]
    private string _creditsText = "Sin puntos todavía.";

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Hay sesión abierta: se enseña el panel de la cuenta y no el de entrar.</summary>
    public bool HasSession => Cloud.IsSignedIn;

    /// <summary>Motivo por el que no se puede usar la nube, si falta configuración.</summary>
    public string? ConfigurationProblem =>
        string.IsNullOrWhiteSpace(Cloud.ProjectUrl) || string.IsNullOrWhiteSpace(Cloud.ProjectKey)
            ? "Este equipo no tiene configurada la dirección de la nube."
            : null;

    /// <summary>Lee el saldo y los equipos. Se llama al abrir la ventana y al volver del pago.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        var client = Cloud.Client;
        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(SessionTitle));

        if (client is null || !client.IsSignedIn)
        {
            Devices.Clear();
            PlanText = "Sin plan";
            CreditsText = "Entra con tu cuenta para ver tu plan y tus puntos.";
            return;
        }

        IsBusy = true;

        try
        {
            await client.EnsureFreshSessionAsync(CancellationToken.None);

            // Las impresoras y los miembros los carga la ventana de la nube: se reutiliza.
            await Cloud.RefreshCommand.ExecuteAsync(null);

            await LoadCreditsAsync(client);
            await LoadDevicesAsync(client);

            Status = string.Empty;
        }
        catch (Exception exception) when (exception is CloudException or HttpRequestException or InvalidOperationException or JsonException)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Cierra la sesión en este equipo y vuelve al formulario de entrada.</summary>
    [RelayCommand]
    private async Task SignOutAsync()
    {
        await Cloud.SignOutAsync().ConfigureAwait(true);

        Devices.Clear();
        PlanText = "Sin plan";
        CreditsText = "Has cerrado la sesión en este equipo.";
        Status = string.Empty;

        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(SessionTitle));
    }

    private async Task LoadCreditsAsync(SupabaseClient client)
    {
        var result = await client.RpcAsync("my_credits", new { }, CancellationToken.None);
        var row = FirstRow(result);

        if (row.ValueKind != JsonValueKind.Object)
        {
            PlanText = "Plan gratuito";
            CreditsText = "Aún no has comprado puntos.";
            Balance = 0;
            return;
        }

        Balance = row.TryGetProperty("balance", out var saldo) && saldo.ValueKind == JsonValueKind.Number
            ? saldo.GetInt32()
            : 0;

        var plan = row.TryGetProperty("plan_code", out var codigo) && codigo.ValueKind == JsonValueKind.String
            ? codigo.GetString()
            : null;

        PlanText = string.IsNullOrWhiteSpace(plan)
            ? "Plan gratuito"
            : plan switch
            {
                "ilimitado_mes" or "ilimitado_ano" => "Plan ilimitado",
                _ => "Plan de puntos",
            };

        if (row.TryGetProperty("next_expiry", out var caduca) && caduca.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(caduca.GetString(), out var fecha))
        {
            CreditsText = Balance == 1
                ? $"1 punto · caduca el {fecha.ToLocalTime():d}"
                : $"{Balance} puntos · caducan el {fecha.ToLocalTime():d}";
        }
        else
        {
            CreditsText = Balance == 1 ? "1 punto disponible." : $"{Balance} puntos disponibles.";
        }
    }

    private async Task LoadDevicesAsync(SupabaseClient client)
    {
        var result = await client.RpcAsync("my_devices", new { p_key = _deviceKey }, CancellationToken.None);

        Devices.Clear();

        if (result.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var row in result.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            Devices.Add(new AccountDeviceItem
            {
                Id = row.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var guid) ? guid : Guid.Empty,
                Name = row.TryGetProperty("name", out var nombre) ? nombre.GetString() ?? string.Empty : string.Empty,
                Platform = row.TryGetProperty("platform", out var plataforma) ? plataforma.GetString() ?? string.Empty : string.Empty,
                LastSeen = row.TryGetProperty("last_seen_at", out var visto) && DateTimeOffset.TryParse(visto.GetString(), out var fecha) ? fecha : null,
                Revoked = row.TryGetProperty("revoked", out var revocado) && revocado.ValueKind == JsonValueKind.True,
                IsCurrent = row.TryGetProperty("is_current", out var actual) && actual.ValueKind == JsonValueKind.True,
            });
        }
    }

    /// <summary>Cambia la contraseña de la cuenta sin salir de la ventana.</summary>
    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        var client = Cloud.Client;
        if (client is null || !client.IsSignedIn)
        {
            Status = "Entra con tu cuenta primero.";
            return;
        }

        var nueva = Views.PasswordDialog.Ask("Contraseña nueva (mínimo 6 caracteres):");
        if (string.IsNullOrWhiteSpace(nueva))
        {
            return;
        }

        if (nueva.Length < 6)
        {
            Status = "La contraseña necesita al menos 6 caracteres.";
            return;
        }

        var repetida = Views.PasswordDialog.Ask("Repite la contraseña nueva:");
        if (!string.Equals(nueva, repetida, StringComparison.Ordinal))
        {
            Status = "Las dos contraseñas no coinciden.";
            return;
        }

        IsBusy = true;

        try
        {
            await client.ChangePasswordAsync(nueva, CancellationToken.None);
            Status = "Contraseña cambiada.";
        }
        catch (CloudException exception)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Abre la página de pago del plan de puntos (o del ilimitado si ya lo tiene).</summary>
    [RelayCommand]
    private Task BuyAsync() => OpenCheckoutAsync(PlanText == "Plan ilimitado" ? "ilimitado_mes" : "puntos_100_mes");

    private async Task OpenCheckoutAsync(string plan)
    {
        IsBusy = true;
        Status = "Abriendo la página de pago…";

        try
        {
            var url = await CallFunctionAsync("checkout", new { plan, origin = "https://pidf.app" });
            Open(url);
            Status = "Termina el pago en el navegador; al volver, los puntos aparecen solos.";
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Panel de Stripe para cambiar la tarjeta, cambiar de plan o cancelar.</summary>
    [RelayCommand]
    private async Task ManageAsync()
    {
        IsBusy = true;
        Status = "Abriendo la gestión de la suscripción…";

        try
        {
            var url = await CallFunctionAsync("portal", new { origin = "https://pidf.app" });
            Open(url);
            Status = "Gestiona la suscripción en el navegador.";
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RevokeAsync(AccountDeviceItem? item)
    {
        if (item is null || item.Id == Guid.Empty)
        {
            return;
        }

        await RevokeCoreAsync(new { action = "device", id = item.Id.ToString() }, "Sesión cerrada en ese equipo.");
    }

    /// <summary>Cierra la sesión en todos los equipos menos en este.</summary>
    [RelayCommand]
    private async Task RevokeOthersAsync()
    {
        await RevokeCoreAsync(new { action = "others", key = _deviceKey }, "Se cerró la sesión en los demás equipos.");
    }

    private async Task RevokeCoreAsync(object body, string done)
    {
        var client = Cloud.Client;
        if (client?.Session is null)
        {
            return;
        }

        IsBusy = true;

        try
        {
            var url = $"{Cloud.ProjectUrl.TrimEnd('/')}/functions/v1/session-revoke";
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(body),
            };

            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                client.Session.AccessToken);
            request.Headers.Add("apikey", Cloud.ProjectKey);

            using var response = await Http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(DescribeError(text));
            }

            Status = done;
            await LoadDevicesAsync(client);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<string> CallFunctionAsync(string name, object body)
    {
        var client = Cloud.Client;
        if (client?.Session is null)
        {
            throw new InvalidOperationException("Entra con tu cuenta primero.");
        }

        var url = $"{Cloud.ProjectUrl.TrimEnd('/')}/functions/v1/{name}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(body),
        };

        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Bearer",
            client.Session.AccessToken);
        request.Headers.Add("apikey", Cloud.ProjectKey);

        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(DescribeError(text));
        }

        using var document = JsonDocument.Parse(text);

        return document.RootElement.TryGetProperty("url", out var urlValue) && urlValue.ValueKind == JsonValueKind.String
            ? urlValue.GetString() ?? string.Empty
            : throw new InvalidOperationException("La nube no devolvió la dirección de pago.");
    }

    private static void Open(string url)
        => Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });

    private void OnCloudPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CloudViewModel.IsSignedIn))
        {
            OnPropertyChanged(nameof(HasSession));
            OnPropertyChanged(nameof(SessionTitle));
            OnPropertyChanged(nameof(Initial));

            // Al entrar o salir desde cualquier sitio, se recargan plan, puntos y equipos.
            _ = RefreshAsync();
        }
        else if (e.PropertyName is nameof(CloudViewModel.IsBusy))
        {
            OnPropertyChanged(nameof(HasSession));
            OnPropertyChanged(nameof(SessionTitle));
        }
    }

    private static JsonElement FirstRow(JsonElement result)
        => result.ValueKind == JsonValueKind.Array && result.GetArrayLength() > 0
            ? result[0]
            : default;

    private static string DescribeError(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);

            if (document.RootElement.TryGetProperty("error", out var error))
            {
                return error.GetString() ?? text;
            }

            if (document.RootElement.TryGetProperty("message", out var message))
            {
                return message.GetString() ?? text;
            }
        }
        catch (JsonException)
        {
            // No era JSON: se devuelve el texto tal cual.
        }

        return string.IsNullOrWhiteSpace(text) ? "La nube no respondió." : text;
    }
}
