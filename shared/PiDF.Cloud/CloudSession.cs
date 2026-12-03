using System.Globalization;
using System.Text.Json;

namespace PiDF.Cloud;

/// <summary>Sesión iniciada: credenciales y datos de la cuenta.</summary>
public sealed record CloudSession
{
    public required string AccessToken { get; init; }

    public required string RefreshToken { get; init; }

    public required string UserId { get; init; }

    public required string Email { get; init; }

    /// <summary>Momento en el que caduca el token de acceso.</summary>
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Cuenta (espacio de trabajo) a la que pertenece el usuario.</summary>
    public string? AccountId { get; init; }

    /// <summary>Rol dentro de la cuenta: <c>owner</c>, <c>admin</c> o <c>member</c>.</summary>
    public string? Role { get; init; }

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt.AddSeconds(-30);

    public static CloudSession FromJson(JsonElement root, DateTimeOffset now)
    {
        var accessToken = root.GetProperty("access_token").GetString()
            ?? throw new CloudException("La respuesta de sesión no trae token de acceso.");

        var refreshToken = root.TryGetProperty("refresh_token", out var refresh) && refresh.GetString() is { Length: > 0 } value
            ? value
            : throw new CloudException("La respuesta de sesión no trae token de renovación.");

        var expiresIn = root.TryGetProperty("expires_in", out var expires) && expires.TryGetDouble(out var seconds)
            ? seconds
            : 3600;

        var user = root.GetProperty("user");

        return new CloudSession
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            UserId = user.GetProperty("id").GetString() ?? string.Empty,
            Email = user.TryGetProperty("email", out var email) ? email.GetString() ?? string.Empty : string.Empty,
            ExpiresAt = now.AddSeconds(expiresIn),
        };
    }

    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"{Email} ({UserId})");
}

/// <summary>Error de comunicación o de datos con la nube.</summary>
public sealed class CloudException : Exception
{
    public CloudException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }

    public CloudException(string message, int statusCode, Exception? innerException = null)
        : base(message, innerException) => StatusCode = statusCode;

    public int StatusCode { get; }

    /// <summary>El fallo es de credenciales: hay que volver a iniciar sesión.</summary>
    public bool IsUnauthorized => StatusCode is 401 or 403;
}
