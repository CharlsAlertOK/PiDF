using System.Globalization;

namespace PiDF.Cloud;

/// <summary>
/// Servidor de impresión: mira la cola de la nube, descarga el documento, lo manda a
/// la impresora y deja constancia. Si algo falla, el trabajo <b>vuelve a la cola</b>
/// con la espera correspondiente; nunca se marca como perdido.
/// </summary>
public sealed class PrintQueueAgent
{
    private readonly IPrintQueueTransport _transport;
    private readonly IJobPrinter _printer;
    private readonly Func<DateTimeOffset> _clock;
    private readonly TimeSpan _pollInterval;

    public PrintQueueAgent(
        IPrintQueueTransport transport,
        IJobPrinter printer,
        TimeSpan pollInterval,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(printer);

        _transport = transport;
        _printer = printer;
        _pollInterval = pollInterval <= TimeSpan.Zero ? TimeSpan.FromSeconds(5) : pollInterval;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Se dispara cuando un trabajo se imprime correctamente.</summary>
    public event EventHandler<PrintAttemptResult>? JobPrinted;

    /// <summary>Se dispara cuando un intento falla y el trabajo queda pendiente.</summary>
    public event EventHandler<PrintAttemptResult>? JobRetried;

    /// <summary>
    /// Se dispara cuando el servidor no puede trabajar: sesión caducada, sin red, sin
    /// permiso… El bucle sigue vivo y lo reintenta, pero conviene avisar al usuario.
    /// </summary>
    public event EventHandler<string>? Problem;

    /// <summary>Borrar el archivo de la nube en cuanto se imprima.</summary>
    public bool DeleteAfterPrinting { get; set; }

    /// <summary>
    /// Una vuelta completa: reclamar, descargar, imprimir y anotar el resultado.
    /// </summary>
    public async Task<PrintAttemptResult> ProcessNextAsync(CancellationToken cancellationToken)
    {
        // Antes de nada: credenciales al día. Si el token ronda la hora de vida, se
        // renueva aquí; si no hay sesión o no hay red, esta vuelta se salta.
        try
        {
            await _transport.EnsureReadyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException exception)
        {
            return new PrintAttemptResult(PrintOutcome.Idle, Error: exception.Message);
        }

        PrintJob? job;

        try
        {
            job = await _transport.ClaimNextAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CloudException exception)
        {
            return new PrintAttemptResult(PrintOutcome.Idle, Error: exception.Message);
        }

        if (job is null)
        {
            return new PrintAttemptResult(PrintOutcome.Idle);
        }

        try
        {
            await _transport.MarkPrintingAsync(job, cancellationToken).ConfigureAwait(false);

            var content = await _transport.DownloadAsync(job, cancellationToken).ConfigureAwait(false);

            if (!FileHashing.Matches(content, job.Sha256))
            {
                throw new CloudException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"El archivo de «{job.FileName}» llegó dañado (la huella no coincide)."));
            }

            await _printer.PrintAsync(job, content, cancellationToken).ConfigureAwait(false);
            await _transport
                .MarkPrintedAsync(job, DeleteAfterPrinting, cancellationToken)
                .ConfigureAwait(false);

            var done = new PrintAttemptResult(PrintOutcome.Printed, job);
            JobPrinted?.Invoke(this, done);
            return done;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var state = job with
            {
                Attempts = job.Attempts + 1,
                LastError = exception.Message,
            };

            var retryIn = JobPolicy.BackoffFor(state.Attempts);

            try
            {
                await _transport
                    .ReportFailureAsync(job, exception.Message, retryIn, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (CloudException)
            {
                // Si tampoco se puede avisar a la nube, el arriendo caducará solo y el
                // trabajo volverá a estar disponible. Aquí no hay nada más que hacer.
            }

            var failed = new PrintAttemptResult(PrintOutcome.Retried, state, exception.Message);
            JobRetried?.Invoke(this, failed);
            return failed;
        }
    }

    /// <summary>
    /// Bucle del servidor de impresión: sin parar, una vuelta tras otra. Pensado para
    /// dejarlo corriendo en segundo plano mientras la aplicación esté abierta.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var lastHeartbeat = DateTimeOffset.MinValue;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var now = _clock();
                if (now - lastHeartbeat > TimeSpan.FromSeconds(45))
                {
                    lastHeartbeat = now;
                    await _transport.HeartbeatAsync(cancellationToken).ConfigureAwait(false);
                }

                var result = await ProcessNextAsync(cancellationToken).ConfigureAwait(false);

                if (result.Outcome == PrintOutcome.Idle)
                {
                    if (result.Error is null)
                    {
                        await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        // Sin sesión o sin red: se avisa y se espera más, sin martillear.
                        Problem?.Invoke(this, result.Error);
                        await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Cualquier tropiezo (sin red, servidor caído) solo retrasa la siguiente
                // vuelta: el servidor de impresión no debe morir por eso.
                await Task.Delay(_pollInterval, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
