namespace PiDF.Cloud;

/// <summary>
/// Comunicación con la cola remota. Se abstrae para poder probar el agente sin red
/// y para que sirva igual sobre Supabase, sobre otra API o en local.
/// </summary>
public interface IPrintQueueTransport
{
    /// <summary>
    /// Se llama antes de cada vuelta. Sirve para renovar credenciales o comprobar que la
    /// conexión sigue viva; si falla, la vuelta se salta sin perder ningún trabajo.
    /// </summary>
    Task EnsureReadyAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Reclama el siguiente trabajo listo para este equipo, o <c>null</c> si no hay.</summary>
    Task<PrintJob?> ClaimNextAsync(CancellationToken cancellationToken);

    /// <summary>Descarga el archivo del trabajo desde el almacenamiento privado.</summary>
    Task<byte[]> DownloadAsync(PrintJob job, CancellationToken cancellationToken);

    /// <summary>Marca el trabajo como «enviándose a la impresora».</summary>
    Task MarkPrintingAsync(PrintJob job, CancellationToken cancellationToken);

    /// <summary>Marca el trabajo como impreso.</summary>
    /// <param name="deleteFile">Borrar el archivo de la nube en cuanto se imprima, por seguridad.</param>
    Task MarkPrintedAsync(PrintJob job, bool deleteFile, CancellationToken cancellationToken);

    /// <summary>Devuelve el trabajo a la cola, con el motivo y la espera antes del siguiente intento.</summary>
    Task ReportFailureAsync(PrintJob job, string reason, TimeSpan retryIn, CancellationToken cancellationToken);

    /// <summary>Avisa de que el equipo sigue vivo y con qué impresoras cuenta.</summary>
    Task HeartbeatAsync(CancellationToken cancellationToken);
}

/// <summary>Quien imprime de verdad: en Windows, la cola de impresión del sistema.</summary>
public interface IJobPrinter
{
    Task PrintAsync(PrintJob job, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Resultado de una vuelta del agente.</summary>
public enum PrintOutcome
{
    /// <summary>No había nada que imprimir.</summary>
    Idle = 0,

    /// <summary>Se imprimió y se marcó como tal.</summary>
    Printed = 1,

    /// <summary>Se intentó y no se pudo; queda pendiente para más tarde.</summary>
    Retried = 2,
}

/// <summary>Datos de una vuelta del agente, para la interfaz y para el registro.</summary>
public sealed record PrintAttemptResult(PrintOutcome Outcome, PrintJob? Job = null, string? Error = null);
