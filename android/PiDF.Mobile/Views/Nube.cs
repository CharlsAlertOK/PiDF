using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PiDF.Cloud;
using PiDF.Labels;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Lo que comparten la cuenta y la impresión: el cliente de la nube, las
/// impresoras que puede usar la sesión y el envío de un PDF al PC.
/// </summary>
internal static class Nube
{
    /// <summary>Una impresora y la cuenta a la que pertenece.</summary>
    public sealed record ImpresoraDisponible(CloudPrintService Servicio, CloudPrinter Impresora);

    /// <summary>Clave pública (anon): es segura en el cliente, los permisos los decide RLS.</summary>
    public const string ClavePublica = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6Imd5enp1Ym1sd2xnam12emRibXZpIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTYzMzIzNTQsImV4cCI6MjExMTkwODM1NH0.F7TkLHJIfIhjisWicL0N1c2rdo47KhgcbXb8uNDTxUI";

    public const string UrlProyecto = "https://gyzzubmlwlgjmvzdbmvi.supabase.co";

    public const string ClaveToken = "pidf.refresh";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static SupabaseClient CrearCliente()
        => new(new CloudOptions
        {
            Url = new Uri(UrlProyecto),
            AnonKey = ClavePublica,
            DeviceName = DeviceInfo.Current.Name ?? "Android",
            Platform = "android",
        });

    /// <summary>Cliente con la sesión guardada, o null si no hay o ya no vale.</summary>
    public static async Task<SupabaseClient?> ConSesionAsync()
    {
        string? token;
        try
        {
            // Tras restaurar una copia de seguridad de Android el almacén seguro
            // puede fallar: sin token se trata como sesión cerrada.
            token = await SecureStorage.Default.GetAsync(ClaveToken);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var cliente = CrearCliente();

        try
        {
            var sesion = await cliente.ResumeAsync(token, CancellationToken.None);

            // Supabase rota el token de refresco al retomarlo: si no se guarda el
            // nuevo, la próxima vez la sesión ya no vale.
            await GuardarTokenAsync(sesion.RefreshToken);

            // Cada renovación posterior también rota el token: se guarda al vuelo.
            cliente.SessionRefreshed += async (_, renovada) => await GuardarTokenAsync(renovada.RefreshToken);

            return cliente;
        }
        catch (Exception)
        {
            cliente.Dispose();
            return null;
        }
    }

    /// <summary>Guarda el token de refresco. Si el almacén falla, la sesión sigue en memoria.</summary>
    private static async Task GuardarTokenAsync(string token)
    {
        try
        {
            await SecureStorage.Default.SetAsync(ClaveToken, token);
        }
        catch (Exception)
        {
            // Sin guardar el token nuevo habrá que volver a entrar la próxima vez.
        }
    }

    /// <summary>
    /// La cuenta cuyas impresoras puede usar esta sesión: una cuenta compartida
    /// contigo con impresoras o, si no hay, la tuya.
    /// </summary>
    public static async Task<CloudPrintService> ServicioAsync(SupabaseClient cliente, CancellationToken cancellationToken)
    {
        var cuenta = await CloudAccounts.EnsureAsync(cliente, cancellationToken);
        var cuentas = await CloudAccounts.ListAsync(cliente, cancellationToken);

        CloudAccountInfo? elegida = null;
        foreach (var opcion in cuentas)
        {
            if (!opcion.IsMine && opcion.PrinterCount > 0)
            {
                elegida = opcion;
                break;
            }
        }

        elegida ??= cuentas.Count > 0 ? cuentas[0] : null;
        return new CloudPrintService(cliente, elegida?.Id ?? cuenta.Id);
    }

    /// <summary>
    /// Todas las impresoras que puede usar la sesión: las de su propia cuenta y las
    /// que le haya compartido otra. Si una cuenta falla, las demás siguen valiendo.
    /// </summary>
    public static async Task<IReadOnlyList<ImpresoraDisponible>> ImpresorasAsync(
        SupabaseClient cliente,
        CancellationToken cancellationToken)
    {
        var cuentas = await CloudAccounts.ListAsync(cliente, cancellationToken);

        if (cuentas.Count == 0)
        {
            var propia = await CloudAccounts.EnsureAsync(cliente, cancellationToken);
            cuentas = [new CloudAccountInfo(propia.Id, "Mi cuenta", propia.Role, true, 0)];
        }

        var disponibles = new List<ImpresoraDisponible>();

        foreach (var cuenta in cuentas)
        {
            var servicio = new CloudPrintService(cliente, cuenta.Id);

            IReadOnlyList<CloudPrinter> impresoras;
            try
            {
                impresoras = await servicio.GetPrintersAsync(cancellationToken);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var impresora in impresoras)
            {
                if (!disponibles.Any(disponible => disponible.Impresora.Id == impresora.Id))
                {
                    disponibles.Add(new ImpresoraDisponible(servicio, impresora));
                }
            }
        }

        return disponibles;
    }

    /// <summary>Pide a la nube una dirección de Stripe (pago o gestión) y la abre.</summary>
    public static async Task AbrirStripeAsync(SupabaseClient cliente, string funcion, object cuerpo)
    {
        await cliente.EnsureFreshSessionAsync(CancellationToken.None);

        using var peticion = new HttpRequestMessage(HttpMethod.Post, $"{UrlProyecto}/functions/v1/{funcion}")
        {
            Content = JsonContent.Create(cuerpo),
        };

        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cliente.Session!.AccessToken);
        peticion.Headers.Add("apikey", ClavePublica);

        using var respuesta = await Http.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();

        if (!respuesta.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(DescribeError(texto));
        }

        using var documento = JsonDocument.Parse(texto);
        if (!documento.RootElement.TryGetProperty("url", out var url) || url.GetString() is not { } direccion)
        {
            throw new InvalidOperationException("La respuesta no traía la dirección de pago.");
        }

        await Launcher.Default.OpenAsync(new Uri(direccion));
    }

    /// <summary>Plan, puntos y caducidad de la cuenta, tal como los cuenta la nube.</summary>
    public static async Task<(string Plan, string Puntos)> PlanAsync(SupabaseClient cliente)
    {
        var resultado = await cliente.RpcAsync("my_credits", new { }, CancellationToken.None);

        JsonElement fila = resultado.ValueKind switch
        {
            JsonValueKind.Array when resultado.GetArrayLength() > 0 => resultado[0],
            JsonValueKind.Object => resultado,
            _ => default,
        };

        if (fila.ValueKind != JsonValueKind.Object)
        {
            return ("Plan gratuito", "Sin puntos todavía.");
        }

        var plan = fila.TryGetProperty("plan_code", out var codigo) && codigo.ValueKind == JsonValueKind.String
            ? codigo.GetString()
            : null;

        var nombre = string.IsNullOrWhiteSpace(plan)
            ? "Plan gratuito"
            : plan switch
            {
                "ilimitado_mes" or "ilimitado_ano" => "Plan ilimitado",
                _ => "Plan de puntos",
            };

        var saldo = fila.TryGetProperty("balance", out var puntos) && puntos.ValueKind == JsonValueKind.Number
            ? puntos.GetInt32()
            : 0;

        if (fila.TryGetProperty("next_expiry", out var caduca)
            && caduca.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(caduca.GetString(), out var fecha))
        {
            return (nombre, saldo == 1
                ? $"1 punto · caduca el {fecha.ToLocalTime():d}"
                : $"{saldo} puntos · caducan el {fecha.ToLocalTime():d}");
        }

        return (nombre, saldo == 1 ? "1 punto disponible." : $"{saldo} puntos disponibles.");
    }

    /// <summary>
    /// Recorta las etiquetas 4×6 que haya dentro de la hoja, en el propio móvil y sin
    /// perder calidad (el recorte es vectorial). Así al PC solo le llega lo que hay que
    /// imprimir y el resultado es idéntico al que se ve aquí.
    /// </summary>
    public static List<(string Nombre, byte[] Contenido)> RecortarEtiquetas(string nombre, byte[] contenido, string? password = null)
    {
        var resultado = new List<(string Nombre, byte[] Contenido)>();

        try
        {
            using var documento = PdfiumDocument.Load(contenido, password);

            var detectadas = LabelDetector
                .Order(LabelDetector.DetectDocument(
                    documento,
                    new LabelDetectionOptions { LabelSize = LabelSize.FourBySix },
                    cancellationToken: CancellationToken.None))
                .ToList();

            if (detectadas.Count == 0)
            {
                return resultado;
            }

            var recortadas = LabelExtractor.CreateSeparateDocuments(
                contenido,
                detectadas,
                new LabelExportOptions
                {
                    LabelSize = LabelSize.FourBySix,
                    RotateToFitLabel = true,
                    Password = password,
                });

            var baseNombre = System.IO.Path.GetFileNameWithoutExtension(nombre);
            for (var i = 0; i < recortadas.Count; i++)
            {
                resultado.Add(($"{baseNombre}-etiqueta-{i + 1}.pdf", recortadas[i]));
            }
        }
        catch (Exception)
        {
            // Si el documento no se puede analizar, se envía tal cual: mejor eso que nada.
            resultado.Clear();
        }

        return resultado;
    }

    public const string ClaveDispositivo = "pidf.dispositivo";

    /// <summary>Un equipo con la sesión abierta, tal como lo cuenta la nube.</summary>
    public sealed record Dispositivo(
        Guid Id,
        string Nombre,
        string Plataforma,
        DateTimeOffset? Visto,
        bool Revocado,
        bool EsEste);

    /// <summary>Clave estable del teléfono: identifica la sesión y permite cerrarla desde otro equipo.</summary>
    public static string ClaveDeEsteEquipo()
    {
        var clave = Preferences.Default.Get(ClaveDispositivo, string.Empty);

        if (!string.IsNullOrWhiteSpace(clave))
        {
            return clave;
        }

        clave = Guid.NewGuid().ToString("n");
        Preferences.Default.Set(ClaveDispositivo, clave);
        return clave;
    }

    /// <summary>
    /// Da de alta el teléfono en la cuenta. Devuelve false si le cerraron la sesión
    /// desde otro equipo, para no dejar entrar a un dispositivo expulsado.
    /// </summary>
    public static async Task<bool> RegistrarDispositivoAsync(SupabaseClient cliente, CancellationToken cancellationToken)
    {
        var resultado = await cliente.RpcAsync(
            "register_device",
            new
            {
                p_key = ClaveDeEsteEquipo(),
                p_name = DeviceInfo.Current.Name ?? "Android",
                p_platform = "android",
                p_version = AppInfo.Current.VersionString,
            },
            cancellationToken);

        var fila = resultado.ValueKind switch
        {
            JsonValueKind.Array when resultado.GetArrayLength() > 0 => resultado[0],
            JsonValueKind.Object when resultado.TryGetProperty("register_device", out var dentro) => dentro,
            _ => default,
        };

        return fila.ValueKind != JsonValueKind.Object
            || !fila.TryGetProperty("revoked", out var revocado)
            || revocado.ValueKind != JsonValueKind.True;
    }

    /// <summary>Equipos que tienen la sesión abierta en esta cuenta.</summary>
    public static async Task<IReadOnlyList<Dispositivo>> DispositivosAsync(
        SupabaseClient cliente,
        CancellationToken cancellationToken)
    {
        var filas = await cliente.RpcAsync("my_devices", new { p_key = ClaveDeEsteEquipo() }, cancellationToken);

        if (filas.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var lista = new List<Dispositivo>(filas.GetArrayLength());
        foreach (var fila in filas.EnumerateArray())
        {
            if (fila.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            lista.Add(new Dispositivo(
                fila.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var guid) ? guid : Guid.Empty,
                fila.TryGetProperty("name", out var nombre) ? nombre.GetString() ?? "Equipo" : "Equipo",
                fila.TryGetProperty("platform", out var plataforma) ? plataforma.GetString() ?? "desconocido" : "desconocido",
                fila.TryGetProperty("last_seen_at", out var visto)
                    && visto.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(visto.GetString(), out var fecha)
                        ? fecha
                        : null,
                fila.TryGetProperty("revoked", out var revocado) && revocado.ValueKind == JsonValueKind.True,
                fila.TryGetProperty("is_current", out var actual) && actual.ValueKind == JsonValueKind.True));
        }

        return lista;
    }

    /// <summary>Cierra la sesión de un equipo concreto o la de todos menos la de este.</summary>
    public static async Task RevocarSesionesAsync(SupabaseClient cliente, object cuerpo, CancellationToken cancellationToken)
    {
        await cliente.EnsureFreshSessionAsync(cancellationToken);

        using var peticion = new HttpRequestMessage(HttpMethod.Post, $"{UrlProyecto}/functions/v1/session-revoke")
        {
            Content = JsonContent.Create(cuerpo),
        };

        peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cliente.Session!.AccessToken);
        peticion.Headers.Add("apikey", ClavePublica);

        using var respuesta = await Http.SendAsync(peticion, cancellationToken);
        var texto = await respuesta.Content.ReadAsStringAsync(cancellationToken);

        if (!respuesta.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(DescribeError(texto));
        }
    }

    private static string DescribeError(string texto)
    {
        try
        {
            using var documento = JsonDocument.Parse(texto);
            if (documento.RootElement.TryGetProperty("error", out var error))
            {
                return error.GetString() ?? "No se pudo completar la operación.";
            }
        }
        catch (JsonException)
        {
            // Sin JSON: se usa el texto tal cual.
        }

        return string.IsNullOrWhiteSpace(texto) ? "No se pudo completar la operación." : texto;
    }
}
