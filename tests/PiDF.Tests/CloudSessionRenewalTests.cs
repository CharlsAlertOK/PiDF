using System.Net;
using System.Text;
using PiDF.Cloud;

namespace PiDF.Tests;

/// <summary>
/// El servidor de impresión puede estar días encendido: la sesión tiene que renovarse
/// sola y, si ya no vale, avisar en vez de quedarse intentándolo para siempre.
/// </summary>
public sealed class CloudSessionRenewalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK)
        => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Sesion(string acceso, string refresco, int segundos = 3600)
        => string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{{\"access_token\":\"{acceso}\",\"refresh_token\":\"{refresco}\",\"expires_in\":{segundos},\"user\":{{\"id\":\"620e2cc9-c9a9-481c-8fb3-00c8422a84aa\",\"email\":\"pidf.prueba@example.com\"}}}}");

    private sealed class ServidorFalso(Func<HttpRequestMessage, int, HttpResponseMessage> responder) : HttpMessageHandler
    {
        private int _llamadas;

        public List<string> Rutas { get; } = [];

        public List<string?> Tokens { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            _llamadas++;
            Rutas.Add(request.RequestUri!.PathAndQuery);
            Tokens.Add(request.Headers.Authorization?.Parameter);

            return Task.FromResult(responder(request, _llamadas));
        }
    }

    private static SupabaseClient Cliente(ServidorFalso servidor, out HttpClient http)
    {
        http = new HttpClient(servidor, disposeHandler: false);
        return new SupabaseClient(
            new CloudOptions { Url = new Uri("https://proyecto.supabase.co/"), AnonKey = "clave-publica" },
            http);
    }

    [Fact]
    public async Task AnExpiredTokenIsRenewedAndTheRequestRepeats()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri!.PathAndQuery;

            if (ruta.Contains("grant_type=password", StringComparison.Ordinal))
            {
                return Json(Sesion("acceso-1", "refresco-1"));
            }

            if (ruta.Contains("grant_type=refresh_token", StringComparison.Ordinal))
            {
                return Json(Sesion("acceso-2", "refresco-2"));
            }

            // La base de datos rechaza el token viejo y acepta el nuevo.
            return peticion.Headers.Authorization?.Parameter == "acceso-1"
                ? Json("""{"message":"JWT expired"}""", HttpStatusCode.Unauthorized)
                : Json("[]");
        });

        using var cliente = Cliente(servidor, out var http);
        using var _ = http;

        await cliente.SignInAsync("pidf.prueba@example.com", "clave", Ct);

        CloudSession? renovada = null;
        cliente.SessionRefreshed += (_, sesion) => renovada = sesion;

        var filas = await cliente.SelectAsync("print_jobs", "select=*", Ct);

        Assert.Equal(System.Text.Json.JsonValueKind.Array, filas.ValueKind);
        Assert.Equal("acceso-2", cliente.Session!.AccessToken);
        Assert.Equal("refresco-2", renovada?.RefreshToken);

        // Firma, consulta rechazada, renovación y consulta repetida.
        Assert.Equal(4, servidor.Rutas.Count);
        Assert.Contains("grant_type=refresh_token", servidor.Rutas[2], StringComparison.Ordinal);
        Assert.Equal("acceso-2", servidor.Tokens[3]);
    }

    [Fact]
    public async Task ASessionAboutToExpireIsRenewedBeforeUsingIt()
    {
        var servidor = new ServidorFalso((peticion, _) =>
            peticion.RequestUri!.PathAndQuery.Contains("grant_type=password", StringComparison.Ordinal)
                ? Json(Sesion("acceso-1", "refresco-1", segundos: 0))
                : Json(Sesion("acceso-2", "refresco-2")));

        using var cliente = Cliente(servidor, out var http);
        using var _ = http;

        await cliente.SignInAsync("pidf.prueba@example.com", "clave", Ct);
        await cliente.EnsureFreshSessionAsync(Ct);

        Assert.Equal("acceso-2", cliente.Session!.AccessToken);
        Assert.Equal(2, servidor.Rutas.Count);
    }

    [Fact]
    public async Task ARejectedRefreshLeavesTheSessionDeadWithAClearMessage()
    {
        var servidor = new ServidorFalso((peticion, _) =>
            peticion.RequestUri!.PathAndQuery.Contains("grant_type=password", StringComparison.Ordinal)
                ? Json(Sesion("acceso-1", "refresco-1", segundos: 0))
                : Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest));

        using var cliente = Cliente(servidor, out var http);
        using var _ = http;

        await cliente.SignInAsync("pidf.prueba@example.com", "clave", Ct);

        var fallo = await Assert.ThrowsAsync<CloudException>(() => cliente.EnsureFreshSessionAsync(Ct));

        Assert.Equal(401, fallo.StatusCode);
        Assert.Contains("vuelve a iniciar sesión", fallo.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(cliente.IsSignedIn);
    }

    [Fact]
    public async Task WhenThereIsNoSessionTheTurnIsSkippedWithoutClaimingWork()
    {
        var transporte = new TransporteSinSesion();
        var agente = new PrintQueueAgent(transporte, new ImpresoraNula(), TimeSpan.FromSeconds(1));

        var resultado = await agente.ProcessNextAsync(Ct);

        Assert.Equal(PrintOutcome.Idle, resultado.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Error));
        Assert.False(transporte.Reclamo);
    }

    private sealed class TransporteSinSesion : IPrintQueueTransport
    {
        public bool Reclamo { get; private set; }

        public Task EnsureReadyAsync(CancellationToken cancellationToken)
            => throw new CloudException("La sesión ha caducado. Vuelve a iniciar sesión.", 401);

        public Task<PrintJob?> ClaimNextAsync(CancellationToken cancellationToken)
        {
            Reclamo = true;
            return Task.FromResult<PrintJob?>(null);
        }

        public Task<byte[]> DownloadAsync(PrintJob job, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task MarkPrintingAsync(PrintJob job, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task MarkPrintedAsync(PrintJob job, bool deleteFile, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task ReportFailureAsync(PrintJob job, string reason, TimeSpan retryIn, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task HeartbeatAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class ImpresoraNula : IJobPrinter
    {
        public Task PrintAsync(PrintJob job, byte[] content, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
