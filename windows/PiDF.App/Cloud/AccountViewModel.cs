using System.Collections.ObjectModel;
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
/// Ventana «Mi cuenta»: plan, puntos disponibles y los equipos con la sesión abierta.
/// Se compra desde aquí abriendo la página de pago de Stripe en el navegador.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    private readonly SupabaseClient? _client;
    private readonly string _projectUrl;
    private readonly string _projectKey;
    private readonly string _deviceKey;

    public AccountViewModel(SupabaseClient? client, string projectUrl, string projectKey, string deviceKey, string email)
    {
        _client = client;
        _projectUrl = (projectUrl ?? string.Empty).TrimEnd('/');
        _projectKey = projectKey ?? string.Empty;
        _deviceKey = deviceKey ?? string.Empty;
        Email = email ?? string.Empty;

        Status = client is null || !client.IsSignedIn
            ? "Entra en la nube para ver tu plan y tus puntos."
            : string.Empty;
    }

    public string Email { get; }

    public ObservableCollection<AccountDeviceItem> Devices { get; } = [];

    [ObservableProperty]
    private int _balance;

    [ObservableProperty]
    private string _planText = "Plan gratuito";

    [ObservableProperty]
    private string _creditsText = "Sin puntos todavía.";

    [ObservableProperty]
    private string _status = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isSignedIn;

    /// <summary>Lee el saldo y los equipos. Se llama al abrir la ventana.</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_client is null || !_client.IsSignedIn)
        {
            IsSignedIn = false;
            return;
        }

        IsSignedIn = true;
        IsBusy = true;

        try
        {
            await _client.EnsureFreshSessionAsync(CancellationToken.None);

            await LoadCreditsAsync();
            await LoadDevicesAsync();

            Status = string.Empty;
        }
        catch (Exception exception)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadCreditsAsync()
    {
        var result = await _client!.RpcAsync("my_credits", new { }, CancellationToken.None);
        var row = FirstRow(result);

        if (row.ValueKind != JsonValueKind.Object)
        {
            PlanText = "Plan gratuito";
            CreditsText = "Sin puntos todavía.";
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

    private async Task LoadDevicesAsync()
    {
        var result = await _client!.RpcAsync(
            "my_devices",
            new { p_key = _deviceKey },
            CancellationToken.None);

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
        if (_client is null || !_client.IsSignedIn)
        {
            Status = "Entra en la nube primero.";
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
            await _client.ChangePasswordAsync(nueva, CancellationToken.None);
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
            Status = "Termina el pago en el navegador; al volver, pulsa Actualizar.";
        }
        catch (Exception exception)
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
        catch (Exception exception)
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

        await RevokeAsync(new { action = "device", id = item.Id.ToString() }, "Sesión cerrada en ese equipo.");
    }

    /// <summary>Cierra la sesión en todos los equipos menos en este.</summary>
    [RelayCommand]
    private async Task RevokeOthersAsync()
    {
        await RevokeAsync(new { action = "others", key = _deviceKey }, "Se cerró la sesión en los demás equipos.");
    }

    private async Task RevokeAsync(object body, string done)
    {
        IsBusy = true;

        try
        {
            var url = $"{_projectUrl}/functions/v1/session-revoke";
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(body),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _client!.Session!.AccessToken);
            request.Headers.Add("apikey", _projectKey);

            using var response = await Http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(DescribeError(text));
            }

            Status = done;
            await LoadDevicesAsync();
        }
        catch (Exception exception)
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
        if (_client is null || !_client.IsSignedIn)
        {
            throw new InvalidOperationException("Entra en la nube primero.");
        }

        await _client.EnsureFreshSessionAsync(CancellationToken.None);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_projectUrl}/functions/v1/{name}")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _client.Session!.AccessToken);
        request.Headers.Add("apikey", _projectKey);

        using var response = await Http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(DescribeError(text));
        }

        using var document = JsonDocument.Parse(text);
        return document.RootElement.TryGetProperty("url", out var url)
            ? url.GetString() ?? throw new InvalidOperationException("La respuesta no traía la dirección de pago.")
            : throw new InvalidOperationException("La respuesta no traía la dirección de pago.");
    }

    private static string DescribeError(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                return error.GetString() ?? "No se pudo completar la operación.";
            }
        }
        catch (JsonException)
        {
            // Sin JSON: se usa el texto tal cual.
        }

        return string.IsNullOrWhiteSpace(text) ? "No se pudo completar la operación." : text;
    }

    private static JsonElement FirstRow(JsonElement result) => result.ValueKind switch
    {
        JsonValueKind.Array when result.GetArrayLength() > 0 => result[0],
        JsonValueKind.Object => result,
        _ => default,
    };

    private static void Open(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("La dirección de pago no es válida.");
        }

        Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
    }
}
