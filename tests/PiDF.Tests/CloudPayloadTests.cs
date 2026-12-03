using System.Net;
using System.Text;
using PiDF.Cloud;

namespace PiDF.Tests;

/// <summary>
/// Comprueba lo que viaja de verdad al servidor: el estado escrito como el texto del
/// <c>enum</c> de PostgreSQL y los campos que se vacían con <c>null</c>, que PostgREST
/// necesita para poder limpiarlos.
/// </summary>
public sealed class CloudPayloadTests
{
    private sealed class Captura : HttpMessageHandler
    {
        public string Respuesta { get; set; } = "[]";

        public string? Cuerpo { get; private set; }

        public string? Ruta { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Ruta = request.RequestUri?.PathAndQuery;
            Cuerpo = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(Respuesta, Encoding.UTF8, "application/json"),
            };
        }
    }

    private static CloudOptions Opciones() => new()
    {
        Url = new Uri("https://proyecto.supabase.co/"),
        AnonKey = "clave-publica",
    };

    [Fact]
    public async Task CancellingSendsTheStatusAsTextAndOnlyTouchesJobsInProgress()
    {
        var captura = new Captura();
        using var http = new HttpClient(captura, disposeHandler: false);
        using var cliente = new SupabaseClient(Opciones(), http);

        await new CloudPrintService(cliente, Guid.NewGuid())
            .CancelAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        Assert.Contains("status=in.(pending,claimed,printing)", captura.Ruta, StringComparison.Ordinal);
        Assert.Contains("\"status\":\"cancelled\"", captura.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APrinterFailureSendsTheStatusAsTextAndClearsTheLease()
    {
        var captura = new Captura();
        using var http = new HttpClient(captura, disposeHandler: false);
        using var cliente = new SupabaseClient(Opciones(), http);

        var transporte = new SupabasePrintTransport(cliente, Guid.NewGuid());
        var trabajo = new PrintJob
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            FileName = "etiqueta.pdf",
            StoragePath = "cuenta/trabajo/etiqueta.pdf",
        };

        await transporte.ReportFailureAsync(
            trabajo,
            "La impresora está apagada",
            TimeSpan.FromSeconds(30),
            TestContext.Current.CancellationToken);

        Assert.Contains("\"status\":\"pending\"", captura.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("\"attempts\":1", captura.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("\"claimed_at\":null", captura.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResumingASessionExchangesTheStoredRefreshToken()
    {
        var captura = new Captura
        {
            Respuesta = """
                {"access_token":"nuevo-acceso","refresh_token":"rotado","expires_in":3600,
                 "user":{"id":"620e2cc9-c9a9-481c-8fb3-00c8422a84aa","email":"pidf.prueba@example.com"}}
                """,
        };

        using var http = new HttpClient(captura, disposeHandler: false);
        using var cliente = new SupabaseClient(Opciones(), http);

        var sesion = await cliente.ResumeAsync("token-guardado", TestContext.Current.CancellationToken);

        Assert.Contains("grant_type=refresh_token", captura.Ruta, StringComparison.Ordinal);
        Assert.Contains("\"refresh_token\":\"token-guardado\"", captura.Cuerpo, StringComparison.Ordinal);
        Assert.Equal("nuevo-acceso", sesion.AccessToken);

        // Supabase rota el token: hay que quedarse con el nuevo.
        Assert.Equal("rotado", sesion.RefreshToken);
        Assert.Equal("pidf.prueba@example.com", sesion.Email);
    }
}
