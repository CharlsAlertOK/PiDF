using System.Globalization;
using System.Text.Json;

namespace PiDF.Cloud;

/// <summary>Cuenta (espacio de trabajo) del usuario que ha iniciado sesión.</summary>
public sealed record CloudAccount(Guid Id, string Role);

/// <summary>Resolución de la cuenta a la que pertenece el usuario.</summary>
public static class CloudAccounts
{
    /// <summary>
    /// Devuelve la cuenta del usuario y, si es la primera vez que entra, se la crea.
    /// Lo hace una función de la base de datos para que el cliente no pueda elegir a
    /// qué cuenta se apunta.
    /// </summary>
    public static async Task<CloudAccount> EnsureAsync(SupabaseClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        var result = await client.RpcAsync("ensure_account", null, cancellationToken).ConfigureAwait(false);

        var id = result.ValueKind switch
        {
            JsonValueKind.String => result.GetString(),
            JsonValueKind.Object when result.TryGetProperty("ensure_account", out var value) => value.GetString(),
            _ => null,
        };

        if (id is null || !Guid.TryParse(id, out var accountId) || accountId == Guid.Empty)
        {
            throw new CloudException("No se pudo determinar la cuenta del usuario.");
        }

        return new CloudAccount(accountId, "owner");
    }

    /// <summary>
    /// Todas las cuentas del usuario: la suya y las que le hayan compartido. La suya va
    /// primero y con <c>IsMine</c> a true.
    /// </summary>
    public static async Task<IReadOnlyList<CloudAccountInfo>> ListAsync(
        SupabaseClient client,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);

        var rows = await client.RpcAsync("list_accounts", null, cancellationToken).ConfigureAwait(false);
        if (rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var cuentas = new List<CloudAccountInfo>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            if (!row.TryGetProperty("account_id", out var id)
                || id.ValueKind != JsonValueKind.String
                || !Guid.TryParse(id.GetString(), out var cuentaId))
            {
                continue;
            }

            cuentas.Add(new CloudAccountInfo(
                cuentaId,
                row.TryGetProperty("name", out var nombre) ? nombre.GetString() ?? "Mi cuenta" : "Mi cuenta",
                row.TryGetProperty("role", out var rol) ? rol.GetString() ?? "member" : "member",
                row.TryGetProperty("is_mine", out var mia) && mia.ValueKind == JsonValueKind.True,
                row.TryGetProperty("printer_count", out var cuantas) && cuantas.TryGetInt32(out var numero) ? numero : 0));
        }

        return cuentas;
    }
}

/// <summary>Impresora que este equipo ofrece a la cuenta.</summary>
/// <param name="Name">Nombre tal y como lo ve el sistema operativo.</param>
/// <param name="IsLabelPrinter">Si es una impresora de etiquetas.</param>
/// <param name="LabelSize">Tamaño de etiqueta que usa, por ejemplo <c>4x6</c>.</param>
public sealed record PrinterBinding(string Name, bool IsLabelPrinter, string? LabelSize);

/// <summary>
/// Transporte del servidor de impresión sobre Supabase: reclama trabajos, descarga el
/// archivo, anota el resultado y publica las impresoras del equipo.
/// </summary>
public sealed class SupabasePrintTransport : IPrintQueueTransport
{
    private readonly SupabaseClient _client;

    public SupabasePrintTransport(SupabaseClient client, Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentOutOfRangeException.ThrowIfEqual(deviceId, Guid.Empty);

        _client = client;
        DeviceId = deviceId;
    }

    public Guid DeviceId { get; }

    /// <summary>Renueva el token si hace falta antes de reclamar trabajo.</summary>
    public Task EnsureReadyAsync(CancellationToken cancellationToken)
        => _client.EnsureFreshSessionAsync(cancellationToken);

    public async Task<PrintJob?> ClaimNextAsync(CancellationToken cancellationToken)
    {
        var result = await _client
            .RpcAsync("claim_print_job", new { p_device_id = DeviceId }, cancellationToken)
            .ConfigureAwait(false);

        // La función devuelve un conjunto de filas (0 o 1).
        if (result.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in result.EnumerateArray())
            {
                return PrintJob.FromJson(row);
            }

            return null;
        }

        return result.ValueKind == JsonValueKind.Object ? PrintJob.FromJson(result) : null;
    }

    public Task<byte[]> DownloadAsync(PrintJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        return _client.DownloadFileAsync(CloudPrintService.BucketName, job.StoragePath, cancellationToken);
    }

    public Task MarkPrintingAsync(PrintJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        return _client.UpdateAsync(
            "print_jobs",
            $"id=eq.{job.Id}",
            new { status = PrintJob.ToSql(PrintJobStatus.Printing) },
            cancellationToken);
    }

    public async Task MarkPrintedAsync(PrintJob job, bool deleteFile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        await _client.UpdateAsync(
            "print_jobs",
            $"id=eq.{job.Id}",
            new
            {
                status = PrintJob.ToSql(PrintJobStatus.Printed),
                printed_at = DateTimeOffset.UtcNow,
                last_error = (string?)null,
                file_deleted = deleteFile,
            },
            cancellationToken).ConfigureAwait(false);

        if (!deleteFile)
        {
            return;
        }

        try
        {
            await _client
                .DeleteFileAsync(CloudPrintService.BucketName, job.StoragePath, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (CloudException)
        {
            // Si no se puede borrar ahora, la retención lo hará igualmente.
        }
    }

    public Task ReportFailureAsync(
        PrintJob job,
        string reason,
        TimeSpan retryIn,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        var patch = new
        {
            status = PrintJob.ToSql(PrintJobStatus.Pending),
            attempts = job.Attempts + 1,
            last_error = Limit(reason, 500),
            next_attempt_at = DateTimeOffset.UtcNow.Add(retryIn),
            claimed_at = (DateTimeOffset?)null,
        };

        return _client.UpdateAsync("print_jobs", $"id=eq.{job.Id}", patch, cancellationToken);
    }

    public Task HeartbeatAsync(CancellationToken cancellationToken)
        => _client.UpdateAsync(
            "devices",
            $"id=eq.{DeviceId}",
            new { last_seen_at = DateTimeOffset.UtcNow, is_print_server = true },
            cancellationToken);

    /// <summary>Publica en la cuenta las impresoras de este equipo (o las actualiza).</summary>
    public async Task PublishPrintersAsync(
        Guid accountId,
        IReadOnlyList<PrinterBinding> printers,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(printers);

        foreach (var printer in printers)
        {
            var query = string.Create(
                CultureInfo.InvariantCulture,
                $"select=id&device_id=eq.{DeviceId}&name=eq.{Uri.EscapeDataString(printer.Name)}");

            var existing = await _client.SelectAsync("printers", query, cancellationToken).ConfigureAwait(false);
            var exists = existing.ValueKind == JsonValueKind.Array && existing.GetArrayLength() > 0;

            if (exists)
            {
                await _client.UpdateAsync(
                    "printers",
                    string.Create(CultureInfo.InvariantCulture, $"device_id=eq.{DeviceId}&name=eq.{Uri.EscapeDataString(printer.Name)}"),
                    new { is_label = printer.IsLabelPrinter, label_size = printer.LabelSize },
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _client.InsertAsync(
                    "printers",
                    new
                    {
                        account_id = accountId,
                        device_id = DeviceId,
                        name = printer.Name,
                        is_label = printer.IsLabelPrinter,
                        label_size = printer.LabelSize,
                        created_at = DateTimeOffset.UtcNow,
                    },
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string Limit(string text, int maximum)
        => text.Length <= maximum ? text : text[..maximum];
}
