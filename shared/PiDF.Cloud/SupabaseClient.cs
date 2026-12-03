using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace PiDF.Cloud;

/// <summary>
/// Cliente mínimo de Supabase: inicio de sesión, consultas a la base de datos
/// (PostgREST) y archivos (Storage).
/// </summary>
/// <remarks>
/// Solo usa la clave pública del proyecto. Todos los permisos reales los deciden las
/// políticas RLS de la base de datos a partir del token del usuario que ha iniciado
/// sesión, así que un cliente manipulado no puede ver datos de otra cuenta.
/// </remarks>
public sealed class SupabaseClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Para los <c>PATCH</c>: en PostgREST un campo ausente se deja como está y un
    /// <c>null</c> lo borra, así que aquí los <c>null</c> sí deben viajar.
    /// </summary>
    private static readonly JsonSerializerOptions PatchJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CloudOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private CloudSession? _session;

    public SupabaseClient(CloudOptions options, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(100) };
        _ownsHttpClient = httpClient is null;
    }

    public CloudSession? Session => _session;

    public bool IsSignedIn => _session is not null;

    // --- Sesión ---------------------------------------------------------------

    /// <summary>
    /// Retoma una sesión guardada usando su token de renovación, sin volver a pedir la
    /// contraseña. Supabase rota el token en cada uso, así que hay que guardar el nuevo.
    /// </summary>
    public async Task<CloudSession> ResumeAsync(string refreshToken, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        var response = await SendAsync(
            HttpMethod.Post,
            "auth/v1/token?grant_type=refresh_token",
            new { refresh_token = refreshToken },
            authenticated: false,
            cancellationToken).ConfigureAwait(false);

        _session = CloudSession.FromJson(response, DateTimeOffset.UtcNow);
        return _session;
    }

    /// <summary>Inicia sesión con correo y contraseña.</summary>
    public async Task<CloudSession> SignInAsync(string email, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var body = new { email, password };
        var response = await SendAsync(
            HttpMethod.Post,
            "auth/v1/token?grant_type=password",
            body,
            authenticated: false,
            cancellationToken).ConfigureAwait(false);

        _session = CloudSession.FromJson(response, DateTimeOffset.UtcNow);
        return _session;
    }

    /// <summary>
    /// Crea una cuenta nueva. Si el proyecto exige confirmar el correo, la sesión
    /// llega vacía y hay que confirmar antes de entrar; si no, entra directamente.
    /// </summary>
    public async Task<CloudSession?> SignUpAsync(string email, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var response = await SendAsync(
            HttpMethod.Post,
            "auth/v1/signup",
            new { email, password },
            authenticated: false,
            cancellationToken).ConfigureAwait(false);

        // Sin confirmación pendiente, la respuesta trae los tokens de sesión.
        if (response.ValueKind == JsonValueKind.Object
            && response.TryGetProperty("access_token", out _)
            && response.TryGetProperty("refresh_token", out _))
        {
            _session = CloudSession.FromJson(response, DateTimeOffset.UtcNow);
            return _session;
        }

        return null;
    }

    /// <summary>Renueva el token de acceso con el de renovación.</summary>
    public async Task<CloudSession> RefreshAsync(CancellationToken cancellationToken)
    {
        var current = _session
            ?? throw new CloudException("No hay ninguna sesión iniciada.", 401);

        var body = new { refresh_token = current.RefreshToken };
        var response = await SendAsync(
            HttpMethod.Post,
            "auth/v1/token?grant_type=refresh_token",
            body,
            authenticated: false,
            cancellationToken).ConfigureAwait(false);

        var refreshed = CloudSession.FromJson(response, DateTimeOffset.UtcNow);
        _session = refreshed with { AccountId = current.AccountId, Role = current.Role };
        return _session;
    }

    /// <summary>
    /// Pide a Supabase que envíe al correo un código de restablecimiento. El correo lo
    /// manda la plantilla de «recovery» del proyecto, que incluye <c>{{ .Token }}</c>.
    /// </summary>
    public async Task RequestPasswordResetCodeAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        await SendAsync(
            HttpMethod.Post,
            "auth/v1/recover",
            new { email },
            authenticated: false,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Canjea el código recibido por correo y deja la sesión lista para cambiar la contraseña.</summary>
    public async Task<CloudSession> VerifyPasswordResetCodeAsync(
        string email,
        string code,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var body = new { email, token = code.Trim(), type = "recovery" };
        var response = await SendAsync(
            HttpMethod.Post,
            "auth/v1/verify",
            body,
            authenticated: false,
            cancellationToken).ConfigureAwait(false);

        _session = CloudSession.FromJson(response, DateTimeOffset.UtcNow);
        return _session;
    }

    /// <summary>Cambia la contraseña del usuario con la sesión actual.</summary>
    public async Task ChangePasswordAsync(string newPassword, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newPassword);

        // Supabase exige que la sesión sea reciente para este cambio; si no, devuelve 403.
        await SendAsync(
            HttpMethod.Put,
            "auth/v1/user",
            new { password = newPassword },
            authenticated: true,
            cancellationToken).ConfigureAwait(false);
    }

    public void SignOut() => _session = null;

    // --- Base de datos (PostgREST) --------------------------------------------

    /// <summary>Lee filas de una tabla. <paramref name="query"/> es la cadena de PostgREST, por ejemplo <c>select=*&amp;status=eq.pending</c>.</summary>
    public async Task<JsonElement> SelectAsync(string table, string query, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);

        var path = string.IsNullOrEmpty(query) ? $"rest/v1/{table}" : $"rest/v1/{table}?{query}";
        return await SendAsync(HttpMethod.Get, path, null, authenticated: true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Inserta una fila y devuelve lo insertado.</summary>
    public async Task<JsonElement> InsertAsync(string table, object row, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        ArgumentNullException.ThrowIfNull(row);

        return await SendAsync(
            HttpMethod.Post,
            $"rest/v1/{table}",
            row,
            authenticated: true,
            cancellationToken,
            prefer: "return=representation").ConfigureAwait(false);
    }

    /// <summary>Actualiza filas que cumplan el filtro.</summary>
    public async Task UpdateAsync(string table, string filter, object patch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        ArgumentException.ThrowIfNullOrWhiteSpace(filter);

        await SendAsync(
            HttpMethod.Patch,
            $"rest/v1/{table}?{filter}",
            patch,
            authenticated: true,
            cancellationToken,
            writeNulls: true).ConfigureAwait(false);
    }

    /// <summary>Borra filas que cumplan el filtro.</summary>
    public async Task DeleteAsync(string table, string filter, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        ArgumentException.ThrowIfNullOrWhiteSpace(filter);

        await SendAsync(
            HttpMethod.Delete,
            $"rest/v1/{table}?{filter}",
            null,
            authenticated: true,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Llama a una función de la base de datos (por ejemplo la que reclama un trabajo).</summary>
    public async Task<JsonElement> RpcAsync(string function, object? arguments, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(function);

        return await SendAsync(
            HttpMethod.Post,
            $"rest/v1/rpc/{function}",
            arguments ?? new { },
            authenticated: true,
            cancellationToken).ConfigureAwait(false);
    }

    // --- Archivos (Storage) ---------------------------------------------------

    /// <summary>Sube un archivo al bucket privado.</summary>
    public async Task UploadAsync(
        string bucket,
        string path,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(_options.Url, $"storage/v1/object/{bucket}/{path}"));

        ApplyHeaders(request, authenticated: true);
        request.Headers.TryAddWithoutValidation("x-upsert", "false");

        var body = new ByteArrayContent(content);
        body.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content = body;

        await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Descarga un archivo del bucket privado.</summary>
    public async Task<byte[]> DownloadFileAsync(string bucket, string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(_options.Url, $"storage/v1/object/{bucket}/{path}"));

        ApplyHeaders(request, authenticated: true);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Borra un archivo del bucket privado.</summary>
    public async Task DeleteFileAsync(string bucket, string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            new Uri(_options.Url, $"storage/v1/object/{bucket}/{path}"));

        ApplyHeaders(request, authenticated: true);
        await ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
    }

    // --- Interior -------------------------------------------------------------

    private void ApplyHeaders(HttpRequestMessage request, bool authenticated)
    {
        request.Headers.TryAddWithoutValidation("apikey", _options.AnonKey);

        var token = authenticated && _session is not null ? _session.AccessToken : _options.AnonKey;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<JsonElement> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        bool authenticated,
        CancellationToken cancellationToken,
        string? prefer = null,
        bool writeNulls = false)
    {
        using var request = new HttpRequestMessage(method, new Uri(_options.Url, path));
        ApplyHeaders(request, authenticated);

        if (prefer is not null)
        {
            request.Headers.TryAddWithoutValidation("Prefer", prefer);
        }

        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, writeNulls ? PatchJsonOptions : JsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private async Task ExecuteAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await CreateExceptionAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<CloudException> CreateExceptionAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var detail = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "La sesión ha caducado. Vuelve a iniciar sesión.",
            HttpStatusCode.Forbidden => "La cuenta no tiene permiso para esta operación.",
            HttpStatusCode.NotFound => "No se encontró el recurso en la nube.",
            (HttpStatusCode)429 => "Demasiadas peticiones seguidas. Espera un momento.",
            _ when !string.IsNullOrWhiteSpace(detail) => Limit(detail, 300),
            _ => "La nube devolvió un error.",
        };

        return new CloudException(
            string.Create(CultureInfo.InvariantCulture, $"({(int)response.StatusCode}) {message}"),
            (int)response.StatusCode);
    }

    private static string Limit(string text, int maximum)
        => text.Length <= maximum ? text : text[..maximum] + "…";

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _http.Dispose();
        }
    }
}
