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

/// <summary>Persona que forma parte de la cuenta.</summary>
public sealed record CloudMember(Guid UserId, string Email, string Role, bool IsMe)
{
    public bool IsOwner => string.Equals(Role, "owner", StringComparison.Ordinal);

    public string RoleText => Role switch
    {
        "owner" => "dueño",
        "admin" => "administrador",
        _ => "miembro",
    };
}

/// <summary>Cuenta a la que pertenece el usuario: la suya o una que le han compartido.</summary>
public sealed record CloudAccountInfo(Guid Id, string Name, string Role, bool IsMine, int PrinterCount);

/// <summary>Licencia del servicio en la nube. Sin licencia, el plan es gratuito.</summary>
public sealed record CloudLicense(string Plan, string Status, DateTimeOffset? ValidUntil, int Seats)
{
    public static CloudLicense Free { get; } = new("free", "active", null, 0);

    public bool IsPremium =>
        string.Equals(Plan, "pro", StringComparison.Ordinal) &&
        string.Equals(Status, "active", StringComparison.Ordinal) &&
        (ValidUntil is null || ValidUntil > DateTimeOffset.UtcNow);

    public string Summary
    {
        get
        {
            if (!IsPremium)
            {
                return string.Equals(Status, "active", StringComparison.Ordinal)
                    ? "Plan gratuito · activa la nube en la web de πDF"
                    : $"Plan gratuito · la licencia está {Status}";
            }

            return ValidUntil is null
                ? "Plan con licencia · sin caducidad"
                : $"Plan con licencia · hasta el {ValidUntil.Value.ToLocalTime():d}";
        }
    }
}

/// <summary>Un cambio de estado de un trabajo de impresión, tal y como lo guarda la auditoría.</summary>
/// <param name="Status">Estado al que pasó (<c>pending</c>, <c>claimed</c>, <c>printed</c>…).</param>
/// <param name="Detail">Texto explicativo generado por la base de datos.</param>
/// <param name="Actor">Quién lo cambió, si se sabe.</param>
public sealed record CloudJobEvent(
    DateTimeOffset CreatedAt,
    string Status,
    string? Detail,
    string? Actor);

/// <summary>Opciones de un envío a imprimir.</summary>
public sealed class SendToPrinterOptions{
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

    // --- Licencia -------------------------------------------------------------

    /// <summary>
    /// Plan del servicio en la nube de esta cuenta. El servidor es quien manda: si
    /// devuelve gratuito, la nube rechaza los envíos y el uso compartido aunque esta
    /// copia del programa esté modificada.
    /// </summary>
    public async Task<CloudLicense> GetLicenseAsync(CancellationToken cancellationToken)
    {
        var rows = await _client.RpcAsync("my_license", null, cancellationToken).ConfigureAwait(false);

        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() == 0)
        {
            return CloudLicense.Free;
        }

        var row = rows[0];
        var plan = ReadString(row, "plan") ?? "free";
        var status = ReadString(row, "status") ?? "active";
        var seats = row.TryGetProperty("seats", out var seatsValue) && seatsValue.TryGetInt32(out var numero)
            ? numero
            : 0;

        DateTimeOffset? until = null;
        if (row.TryGetProperty("valid_until", out var untilValue) &&
            untilValue.ValueKind == JsonValueKind.String &&
            untilValue.TryGetDateTimeOffset(out var fecha))
        {
            until = fecha;
        }

        return new CloudLicense(plan, status, until, seats);
    }

    // --- Personas -------------------------------------------------------------

    /// <summary>Miembros de la cuenta con su correo y su rol.</summary>
    public async Task<IReadOnlyList<CloudMember>> GetMembersAsync(CancellationToken cancellationToken)
    {
        var rows = await _client.RpcAsync("list_members", null, cancellationToken).ConfigureAwait(false);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var miembros = new List<CloudMember>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            miembros.Add(new CloudMember(
                ReadGuid(row, "user_id"),
                ReadString(row, "email") ?? "desconocido",
                ReadString(row, "role") ?? "member",
                row.TryGetProperty("is_me", out var yo) && yo.ValueKind == JsonValueKind.True));
        }

        return miembros;
    }

    /// <summary>
    /// Invita por correo. Devuelve <c>member</c> si la persona ya tiene cuenta y entra
    /// al momento, o <c>pending</c> si tendrá que registrarse con ese correo.
    /// </summary>
    public async Task<string> InviteAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        var resultado = await _client
            .RpcAsync("invite_member", new { p_email = email.Trim(), p_role = "member" }, cancellationToken)
            .ConfigureAwait(false);

        return resultado.ValueKind == JsonValueKind.String ? resultado.GetString() ?? "pending" : "pending";
    }

    /// <summary>Saca a una persona de la cuenta (el dueño no se puede quitar).</summary>
    public Task RemoveMemberAsync(Guid userId, CancellationToken cancellationToken)
        => _client.RpcAsync("revoke_member", new { p_user = userId }, cancellationToken);

    /// <summary>Personas con las que está compartida una impresora.</summary>
    public async Task<IReadOnlyList<Guid>> GetPrinterSharesAsync(Guid printerId, CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"select=user_id&printer_id=eq.{printerId}");

        var rows = await _client.SelectAsync("printer_shares", query, cancellationToken).ConfigureAwait(false);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var usuarios = new List<Guid>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            var id = ReadGuid(row, "user_id");
            if (id != Guid.Empty)
            {
                usuarios.Add(id);
            }
        }

        return usuarios;
    }

    /// <summary>Comparte o deja de compartir una impresora con una persona.</summary>
    public Task SetPrinterShareAsync(Guid printerId, Guid userId, bool shared, CancellationToken cancellationToken)
        => _client.RpcAsync(
            "set_printer_share",
            new { p_printer = printerId, p_user = userId, p_shared = shared },
            cancellationToken);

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

    /// <summary>
    /// Traza de un trabajo: cada cambio de estado que registró el disparador de la base de
    /// datos, del más antiguo al más reciente. Sirve para saber qué pasó sin abrir Supabase.
    /// </summary>
    public async Task<IReadOnlyList<CloudJobEvent>> GetJobEventsAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var query = string.Create(
            CultureInfo.InvariantCulture,
            $"select=created_at,status,detail,actor&job_id=eq.{jobId}&order=created_at.asc&limit=100");

        var rows = await _client.SelectAsync("job_events", query, cancellationToken).ConfigureAwait(false);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var events = new List<CloudJobEvent>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            static string? Text(JsonElement element, string name)
                => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;

            var created = Text(row, "created_at") is { Length: > 0 } text
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var date)
                    ? date
                    : DateTimeOffset.UtcNow;

            events.Add(new CloudJobEvent(
                created,
                Text(row, "status") ?? string.Empty,
                Text(row, "detail"),
                Text(row, "actor")));
        }

        return events;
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
