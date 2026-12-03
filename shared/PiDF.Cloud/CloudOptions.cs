namespace PiDF.Cloud;

/// <summary>
/// Configuración de la conexión con Supabase.
/// </summary>
/// <remarks>
/// La clave que se usa aquí es la <c>anon</c> (pública): está pensada para ir dentro
/// de la aplicación. La clave <c>service_role</c> <b>nunca</b> se embarca en el
/// cliente, porque salta todas las políticas de seguridad.
/// </remarks>
public sealed class CloudOptions
{
    /// <summary>Dirección del proyecto, por ejemplo <c>https://abcd.supabase.co</c>.</summary>
    public required Uri Url { get; init; }

    /// <summary>Clave pública del proyecto (<c>anon</c> o <c>publishable</c>).</summary>
    public required string AnonKey { get; init; }

    /// <summary>Nombre que este equipo muestra en la lista de dispositivos.</summary>
    public string DeviceName { get; init; } = Environment.MachineName;

    /// <summary>Plataforma del dispositivo: <c>windows</c>, <c>android</c>, <c>ios</c>.</summary>
    public string Platform { get; init; } = "windows";

    /// <summary>Cada cuánto pregunta el servidor de impresión si hay trabajo nuevo.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Tiempo que un trabajo queda «en curso» antes de volver a la cola. Evita que un
    /// equipo apagado a mitad de impresión bloquee el trabajo para siempre.
    /// </summary>
    public TimeSpan LeaseDuration { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Días que se conserva un trabajo en el historial antes de borrarse.</summary>
    public int RetentionDays { get; init; } = 30;

    /// <summary>Minuto entre comprobaciones de «¿sigo vivo?» del servidor de impresión.</summary>
    public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(45);
}
