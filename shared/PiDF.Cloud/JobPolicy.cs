using System.Globalization;
using System.Security.Cryptography;

namespace PiDF.Cloud;

/// <summary>
/// Reglas puras de la cola: cuándo reintentar, cuándo caduca un arriendo y cuándo
/// sale un trabajo del historial. Sin red y sin estado, para poder probarlas.
/// </summary>
public static class JobPolicy
{
    /// <summary>Máximo tiempo de espera entre reintentos.</summary>
    public static readonly TimeSpan MaximumBackoff = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Espera antes del siguiente intento. Crece con los fallos, pero nunca pasa de
    /// <see cref="MaximumBackoff"/>: el trabajo sigue pendiente, no se descarta.
    /// </summary>
    public static TimeSpan BackoffFor(int attempts)
    {
        var seconds = attempts switch
        {
            <= 0 => 0,
            1 => 10,
            2 => 30,
            3 => 60,
            4 => 120,
            5 => 300,
            _ => 600,
        };

        var span = TimeSpan.FromSeconds(seconds);
        return span > MaximumBackoff ? MaximumBackoff : span;
    }

    /// <summary>¿El equipo que lo tomó lo ha abandonado? Entonces vuelve a la cola.</summary>
    public static bool IsLeaseExpired(PrintJob job, DateTimeOffset now, TimeSpan lease)
    {
        ArgumentNullException.ThrowIfNull(job);

        return job.Status is PrintJobStatus.Claimed or PrintJobStatus.Printing
            && job.ClaimedAt is { } claimed
            && now - claimed > lease;
    }

    /// <summary>¿Se puede intentar imprimir ahora mismo?</summary>
    public static bool IsReady(PrintJob job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);

        return job.Status == PrintJobStatus.Pending
            && (job.NextAttemptAt is null || job.NextAttemptAt <= now);
    }

    /// <summary>¿Ha pasado la retención y hay que borrarlo?</summary>
    public static bool IsExpired(PrintJob job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job.ExpiresAt <= now;
    }

    /// <summary>Fecha de caducidad a partir de la creación y los días de retención.</summary>
    public static DateTimeOffset ExpiryFor(DateTimeOffset createdAt, int retentionDays)
        => createdAt.AddDays(Math.Max(1, retentionDays));

    /// <summary>
    /// Texto corto y legible para el historial, por ejemplo «Pendiente · 2 intentos».
    /// </summary>
    public static string Describe(PrintJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        var status = job.Status switch
        {
            PrintJobStatus.Pending => "Pendiente",
            PrintJobStatus.Claimed => "En preparación",
            PrintJobStatus.Printing => "Imprimiendo",
            PrintJobStatus.Printed => "Impreso",
            PrintJobStatus.Cancelled => "Cancelado",
            _ => "Desconocido",
        };

        return job.Attempts > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{status} · {job.Attempts} intento(s)")
            : status;
    }
}

/// <summary>Comprobación de integridad del archivo que viaja a la nube.</summary>
public static class FileHashing
{
    /// <summary>SHA-256 en hexadecimal minúscula, el formato que guarda la base de datos.</summary>
    public static string ComputeSha256(ReadOnlySpan<byte> content)
        => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Comprueba que el archivo llegó intacto.</summary>
    public static bool Matches(ReadOnlySpan<byte> content, string? expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
        {
            return true;
        }

        return string.Equals(ComputeSha256(content), expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
