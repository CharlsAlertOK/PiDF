using System.Globalization;
using System.Text.Json;

namespace PiDF.Cloud;

/// <summary>Dispositivo de la cuenta, con su estado de conexión.</summary>
public sealed record CloudDevice(
    Guid Id,
    string Name,
    string Platform,
    bool IsPrintServer,
    DateTimeOffset? LastSeenAt)
{
    public bool IsOnline(DateTimeOffset now) => LastSeenAt is { } seen && now - seen < TimeSpan.FromMinutes(2);
}

/// <summary>Impresora compartida por un equipo de la cuenta.</summary>
public sealed record CloudPrinter(
    Guid Id,
    Guid DeviceId,
    string Name,
    bool IsLabelPrinter,
    string? LabelSize);

/// <summary>Opciones de un envío a imprimir.</summary>
public sealed class SendToPrinterOptions
{
    public int Copies { get; init; } = 1;

    /// <summary>Tamaño de papel exacto, por ejemplo <c>4x6</c>. Vacío: el de la página.</summary>
    public string? PaperSize { get; init; }

    /// <summary>El archivo ya viene recortado a tamaño de etiqueta y no debe escalarse.</summary>
    public bool IsLabel { get; init; }

    /// <summary>Equipo que debe imprimirlo. Si se omite, cualquiera de la cuenta.</summary>
    public Guid? DeviceId { get; init; }

    public Guid? PrinterId { get; init; }

    public string? PrinterName { get; init; }
}

/// <summary>
/// Operaciones de impresión en la nube desde el punto de vista de quien envía:
/// subir el documento, consultar el historial, cancelar y borrar.
/// </summary>
public sealed class CloudPrintService
{
    /// <summary>Nombre del bucket privado de Supabase donde viven los documentos.</summary>
    public const string BucketName = "print-jobs";

    private readonly SupabaseClient _client;

    public CloudPrintService(SupabaseClient client, Guid accountId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentOutOfRangeException.ThrowIfEqual(accountId, Guid.Empty);

        _client = client;
        AccountId = accountId;
    }

    public Guid AccountId { get; }

    /// <summary>
    /// Sube el documento y crea el trabajo. El archivo se queda en la nube hasta que se
    /// imprima (o hasta que caduque la retención de 30 días).
    /// </summary>
    /// <remarks>
    /// Para etiquetas conviene enviar el PDF <b>ya recortado</b> al tamaño exacto: así el
    /// equipo que imprime no tiene que volver a detectar nada y el resultado es idéntico
    /// al que se ve en el móvil.
    /// </remarks>
    public async Task<Guid> SendAsync(
        string fileName,
        byte[] content,
        SendToPrinterOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length == 0)
        {
            throw new CloudException("El documento está vacío.");
        }

        var settings = options ?? new SendToPrinterOptions();
        var jobId = Guid.NewGuid();
        var safeName = SanitizeFileName(fileName);
        var storagePath = string.Create(
            CultureInfo.InvariantCulture,
            $"{AccountId}/{jobId}/{safeName}");

        await _client
            .UploadAsync(BucketName, storagePath, content, "application/pdf", cancellationToken)
            .ConfigureAwait(false);

        var row = new
        {
            id = jobId,
            account_id = AccountId,
            device_id = settings.DeviceId,
            printer_id = settings.PrinterId,
            printer_name = settings.PrinterName,
            file_name = safeName,
            storage_path = storagePath,
            size_bytes = content.LongLength,
            sha256 = FileHashing.ComputeSha256(content),
            copies = Math.Max(1, settings.Copies),
            paper_size = settings.PaperSize,
            is_label = settings.IsLabel,
            status = PrintJob.ToSql(PrintJobStatus.Pending),
            created_at = DateTimeOffset.UtcNow,
        };

        try
        {
            await _client.InsertAsync("print_jobs", row, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException)
        {
            // Si no se pudo crear el trabajo, el archivo suelto no debe quedarse ahí.
            await TryDeleteFileAsync(storagePath, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        return jobId;
    }

    /// <summary>Historial de la cuenta, de lo más reciente a lo más antiguo.</summary>
    public async Task<IReadOnlyList<PrintJob>> GetHistoryAsync(int limit, CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"select=*&order=created_at.desc&limit={Math.Clamp(limit, 1, 500)}");

        var rows = await _client.SelectAsync("print_jobs", query, cancellationToken).ConfigureAwait(false);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var jobs = new List<PrintJob>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            jobs.Add(PrintJob.FromJson(row));
        }

        return jobs;
    }

    /// <summary>Cancela un trabajo que todavía no se ha impreso.</summary>
    public Task CancelAsync(Guid jobId, CancellationToken cancellationToken)
        => _client.UpdateAsync(
            "print_jobs",
            $"id=eq.{jobId}&status=in.({PrintJob.ToSql(PrintJobStatus.Pending)},{PrintJob.ToSql(PrintJobStatus.Claimed)},{PrintJob.ToSql(PrintJobStatus.Printing)})",
            new { status = PrintJob.ToSql(PrintJobStatus.Cancelled), claimed_at = (DateTimeOffset?)null },
            cancellationToken);

    /// <summary>
    /// Borra el trabajo y su archivo. Se usa para el borrado manual por seguridad y para
    /// el borrado automático tras imprimir.
    /// </summary>
    public async Task DeleteAsync(PrintJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        await _client.DeleteAsync("print_jobs", $"id=eq.{job.Id}", cancellationToken).ConfigureAwait(false);
        await TryDeleteFileAsync(job.StoragePath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dispositivos de la cuenta con su última conexión.</summary>
    public async Task<IReadOnlyList<CloudDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        var rows = await _client
            .SelectAsync("devices", "select=*&order=created_at.asc", cancellationToken)
            .ConfigureAwait(false);

        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var devices = new List<CloudDevice>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            devices.Add(new CloudDevice(
                ReadGuid(row, "id"),
                ReadString(row, "name") ?? "Equipo",
                ReadString(row, "platform") ?? "desconocido",
                row.TryGetProperty("is_print_server", out var flag) && flag.ValueKind == JsonValueKind.True,
                ReadDate(row, "last_seen_at")));
        }

        return devices;
    }

    /// <summary>Impresoras publicadas por los equipos de la cuenta.</summary>
    public async Task<IReadOnlyList<CloudPrinter>> GetPrintersAsync(CancellationToken cancellationToken)
    {
        var rows = await _client
            .SelectAsync("printers", "select=*&order=created_at.asc", cancellationToken)
            .ConfigureAwait(false);

        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var printers = new List<CloudPrinter>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            printers.Add(new CloudPrinter(
                ReadGuid(row, "id"),
                ReadGuid(row, "device_id"),
                ReadString(row, "name") ?? "Impresora",
                row.TryGetProperty("is_label", out var flag) && flag.ValueKind == JsonValueKind.True,
                ReadString(row, "label_size")));
        }

        return printers;
    }

    private async Task TryDeleteFileAsync(string path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await _client.DeleteFileAsync(BucketName, path, cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException)
        {
            // El archivo caducará igualmente por la política de retención.
        }
    }

    private static string SanitizeFileName(string name)
    {
        var cleaned = name.Replace("\\", "_", StringComparison.Ordinal)
            .Replace("/", "_", StringComparison.Ordinal)
            .Replace("..", "_", StringComparison.Ordinal);

        return cleaned.Length <= 120 ? cleaned : cleaned[..120];
    }

    private static string? ReadString(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static Guid ReadGuid(JsonElement row, string name)
        => ReadString(row, name) is { Length: > 0 } text && Guid.TryParse(text, out var id) ? id : Guid.Empty;

    private static DateTimeOffset? ReadDate(JsonElement row, string name)
        => ReadString(row, name) is { Length: > 0 } text
            && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var value)
            ? value
            : null;
}
