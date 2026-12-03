using System.Globalization;
using System.Text.Json;

namespace PiDF.Cloud;

/// <summary>Estado de un trabajo de impresión en la cola de la nube.</summary>
public enum PrintJobStatus
{
    /// <summary>En cola: se imprimirá en cuanto haya un equipo disponible.</summary>
    Pending = 0,

    /// <summary>Un equipo lo ha tomado y lo está preparando.</summary>
    Claimed = 1,

    /// <summary>Se está enviando a la impresora.</summary>
    Printing = 2,

    /// <summary>Impreso correctamente.</summary>
    Printed = 3,

    /// <summary>Cancelado por el usuario antes de imprimirse.</summary>
    Cancelled = 4,
}

/// <summary>
/// Un documento enviado a imprimir desde cualquier dispositivo de la cuenta.
/// </summary>
/// <remarks>
/// Lo importante: un trabajo <b>nunca</b> pasa a «fallido». Si la impresora no está,
/// el equipo está apagado o el papel se acabó, vuelve a <see cref="PrintJobStatus.Pending"/>
/// con el error anotado y se reintenta más tarde, hasta que se imprima o el usuario
/// lo cancele.
/// </remarks>
public sealed record PrintJob
{
    public required Guid Id { get; init; }

    public required Guid AccountId { get; init; }

    /// <summary>Equipo que debe imprimirlo (el PC servidor de esa cuenta).</summary>
    public Guid? DeviceId { get; init; }

    public Guid? PrinterId { get; init; }

    /// <summary>Nombre de la impresora tal y como lo ve el equipo servidor.</summary>
    public string? PrinterName { get; init; }

    public required string FileName { get; init; }

    /// <summary>Ruta del archivo dentro del bucket privado.</summary>
    public required string StoragePath { get; init; }

    public long SizeBytes { get; init; }

    /// <summary>Huella SHA-256 del archivo, para comprobar que llegó intacto.</summary>
    public string? Sha256 { get; init; }

    public int Copies { get; init; } = 1;

    /// <summary>Tamaño de papel exacto, por ejemplo <c>4x6</c>. Vacío: el de la página.</summary>
    public string? PaperSize { get; init; }

    /// <summary>Si es una etiqueta, el equipo servidor la imprime a tamaño exacto y sin escalar.</summary>
    public bool IsLabel { get; init; }

    public PrintJobStatus Status { get; init; }

    public int Attempts { get; init; }

    public string? LastError { get; init; }

    /// <summary>Cuándo se puede volver a intentar (backoff tras un fallo).</summary>
    public DateTimeOffset? NextAttemptAt { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? ClaimedAt { get; init; }

    public DateTimeOffset? PrintedAt { get; init; }

    /// <summary>Fecha en la que el trabajo sale del historial y se borra su archivo.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    public string? CreatedByEmail { get; init; }

    public string? DeviceName { get; init; }

    public bool IsFinished => Status is PrintJobStatus.Printed or PrintJobStatus.Cancelled;

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{FileName} · {Status} · intentos {Attempts}");

    /// <summary>
    /// Nombre del estado tal y como lo guarda la base de datos. La columna es un
    /// <c>enum</c> de PostgreSQL, así que viaja como texto y no como número.
    /// </summary>
    public static string ToSql(PrintJobStatus status) => status switch
    {
        PrintJobStatus.Pending => "pending",
        PrintJobStatus.Claimed => "claimed",
        PrintJobStatus.Printing => "printing",
        PrintJobStatus.Printed => "printed",
        PrintJobStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Estado desconocido."),
    };

    /// <summary>Lee el estado de una fila de PostgREST (enum como texto).</summary>
    public static PrintJobStatus ParseStatus(JsonElement row)
    {
        if (!row.TryGetProperty("status", out var value))
        {
            return PrintJobStatus.Pending;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() switch
            {
                "claimed" => PrintJobStatus.Claimed,
                "printing" => PrintJobStatus.Printing,
                "printed" => PrintJobStatus.Printed,
                "cancelled" => PrintJobStatus.Cancelled,
                _ => PrintJobStatus.Pending,
            };
        }

        return value.TryGetInt32(out var number) && Enum.IsDefined(typeof(PrintJobStatus), number)
            ? (PrintJobStatus)number
            : PrintJobStatus.Pending;
    }

    /// <summary>Convierte una fila de PostgREST (snake_case) en un trabajo.</summary>
    public static PrintJob FromJson(JsonElement row)
    {
        static string? Text(JsonElement element, string name)
            => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        static Guid? Id(JsonElement element, string name)
            => Text(element, name) is { Length: > 0 } text && Guid.TryParse(text, out var id) ? id : null;

        static DateTimeOffset Date(JsonElement element, string name, DateTimeOffset fallback)
            => Text(element, name) is { Length: > 0 } text
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var value)
                ? value
                : fallback;

        static int Number(JsonElement element, string name, int fallback)
            => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : fallback;

        static bool Flag(JsonElement element, string name)
            => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

        var created = Date(row, "created_at", DateTimeOffset.UtcNow);

        return new PrintJob
        {
            Id = Id(row, "id") ?? Guid.Empty,
            AccountId = Id(row, "account_id") ?? Guid.Empty,
            DeviceId = Id(row, "device_id"),
            PrinterId = Id(row, "printer_id"),
            PrinterName = Text(row, "printer_name"),
            FileName = Text(row, "file_name") ?? "documento.pdf",
            StoragePath = Text(row, "storage_path") ?? string.Empty,
            SizeBytes = row.TryGetProperty("size_bytes", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
            Sha256 = Text(row, "sha256"),
            Copies = Math.Max(1, Number(row, "copies", 1)),
            PaperSize = Text(row, "paper_size"),
            IsLabel = Flag(row, "is_label"),
            Status = ParseStatus(row),
            Attempts = Number(row, "attempts", 0),
            LastError = Text(row, "last_error"),
            NextAttemptAt = Text(row, "next_attempt_at") is null
                ? null
                : Date(row, "next_attempt_at", created),
            CreatedAt = created,
            ClaimedAt = Text(row, "claimed_at") is null ? null : Date(row, "claimed_at", created),
            PrintedAt = Text(row, "printed_at") is null ? null : Date(row, "printed_at", created),
            ExpiresAt = Date(row, "expires_at", created.AddDays(30)),
            CreatedByEmail = Text(row, "created_by_email"),
            DeviceName = Text(row, "device_name"),
        };
    }
}
