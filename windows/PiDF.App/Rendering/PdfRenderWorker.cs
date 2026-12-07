using System.Collections.Concurrent;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PiDF.Pdfium;

namespace PiDF.App.Rendering;

/// <summary>
/// Hilo de renderizado. PDFium no es seguro entre hilos, así que cada hilo abre
/// su propia instancia del documento desde los mismos bytes.
/// </summary>
internal sealed class PdfRenderWorker : IDisposable
{
    private const int MaxQueuedRequests = 128;
    private const int OpenPageCacheSize = 8;

    private readonly byte[] _content;
    private readonly string? _password;
    private readonly ConcurrentQueue<RenderRequest> _visible = new();
    private readonly ConcurrentQueue<RenderRequest> _queue = new();
    private readonly SemaphoreSlim _signal = new(0);
    private readonly CancellationTokenSource _cancellation = new();
    private Thread? _thread;
    private int _disposed;

    public PdfRenderWorker(byte[] content, string? password)
    {
        _content = content;
        _password = password;
    }

    /// <summary>Se invoca desde el hilo de renderizado; el consumidor debe volver al hilo de interfaz.</summary>
    public event EventHandler<RenderResult>? TileRendered;

    public event EventHandler<Exception>? Failed;

    public void Start()
    {
        if (_thread is not null)
        {
            return;
        }

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "πDF render",
            Priority = ThreadPriority.BelowNormal,
        };

        _thread.Start();
    }

    public void Enqueue(RenderRequest request)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        // Si la cola crece demasiado, se van cayendo las peticiones más viejas: lo que se acaba
        // de pedir (la página que se está mirando) es lo que interesa. Antes se vaciaba la cola
        // entera, y con un documento de muchas páginas eso dejaba la página en blanco.
        var descartadas = 0;

        while (_queue.Count > MaxQueuedRequests && _queue.TryDequeue(out _))
        {
            _signal.Wait(0);
            descartadas++;
        }

        if (descartadas > 0)
        {
            PiDF.App.Services.AppLog.Write("render.log", $"cola llena: se descartaron {descartadas} teselas viejas");
        }

        if (request.Visible)
        {
            _visible.Enqueue(request);
        }
        else
        {
            _queue.Enqueue(request);
        }

        _signal.Release();
    }

    private void Run()
    {
        PdfiumDocument? document = null;
        var pages = new Dictionary<int, LinkedListNode<PdfiumPage>>();
        var pageOrder = new LinkedList<PdfiumPage>();

        try
        {
            document = PdfiumDocument.Load(_content, _password);

            while (!_cancellation.IsCancellationRequested)
            {
                if (!_visible.TryDequeue(out var request) && !_queue.TryDequeue(out request))
                {
                    try
                    {
                        _signal.Wait(_cancellation.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (ObjectDisposedException)
                    {
                        // El documento se está cerrando: se termina sin ruido.
                        break;
                    }

                    continue;
                }

                try
                {
                    var unaTesela = System.Diagnostics.Stopwatch.StartNew();
                    var page = GetPage(document, pages, pageOrder, request.Key.PageIndex);
                    var pixels = new byte[request.Stride * request.TileHeight];

                    page.RenderTile(
                        pixels,
                        request.TileWidth,
                        request.TileHeight,
                        request.Stride,
                        request.PageDeviceWidth,
                        request.PageDeviceHeight,
                        request.TileX,
                        request.TileY,
                        request.Options);

                    var image = BitmapSource.Create(
                        request.TileWidth,
                        request.TileHeight,
                        96 * request.DpiScale,
                        96 * request.DpiScale,
                        PixelFormats.Bgra32,
                        null,
                        pixels,
                        request.Stride);

                    image.Freeze();
                    TileRendered?.Invoke(this, new RenderResult(request.Key, image));

                    // Una tesela que tarda mucho explica que una página tarde en aparecer.
                    if (unaTesela.ElapsedMilliseconds > 400)
                    {
                        PiDF.App.Services.AppLog.Write(
                            "render.log",
                            $"tesela lenta pag={request.Key.PageIndex} {request.TileWidth}x{request.TileHeight} en ({request.TileX},{request.TileY}): {unaTesela.ElapsedMilliseconds} ms");
                    }
                }
                catch (Exception exception)
                {
                    // Cualquier fallo al pintar una tesela se avisa y se sigue con la
                    // siguiente. Antes solo se atrapaba PdfiumException: si saltaba otra cosa,
                    // el hilo moría y el documento entero se quedaba en blanco.
                    PiDF.App.Services.AppLog.Write(
                        "render.log",
                        $"tesela pag={request.Key.PageIndex} {request.TileWidth}x{request.TileHeight} en ({request.TileX},{request.TileY}): {exception.GetType().Name}: {exception.Message}");

                    try
                    {
                        Failed?.Invoke(this, exception);
                    }
                    catch (Exception)
                    {
                        // El aviso tampoco debe tumbar el hilo de pintado.
                    }
                }
            }
        }
        catch (Exception exception)
        {
            // Si el hilo se muere, el documento se queda en blanco para siempre: se apunta
            // todo lo que pase, no solo lo de PDFium.
            PiDF.App.Services.AppLog.Write(
                "render.log",
                $"hilo de pintado detenido: {exception.GetType().Name}: {exception.Message}");

            Failed?.Invoke(this, exception);
        }
        finally
        {
            foreach (var page in pageOrder)
            {
                page.Dispose();
            }

            document?.Dispose();
        }
    }

    private static PdfiumPage GetPage(
        PdfiumDocument document,
        Dictionary<int, LinkedListNode<PdfiumPage>> pages,
        LinkedList<PdfiumPage> order,
        int pageIndex)
    {
        if (pages.TryGetValue(pageIndex, out var node))
        {
            order.Remove(node);
            order.AddFirst(node);
            return node.Value;
        }

        var page = document.LoadPage(pageIndex);
        pages[pageIndex] = order.AddFirst(page)!;

        while (order.Count > OpenPageCacheSize && order.Last is { } last)
        {
            order.RemoveLast();
            pages.Remove(last.Value.Index);
            last.Value.Dispose();
        }

        return page;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cancellation.Cancel();

        try
        {
            _signal.Release();
        }
        catch (ObjectDisposedException)
        {
            // Ya estaba cerrado.
        }
        catch (SemaphoreFullException)
        {
            // No hay tope, pero por si acaso.
        }

        // Si una página grande aún se está pintando, no se espera para siempre ni se cierran
        // los objetos que ese hilo todavía usa: antes se cerraban igualmente y el programa
        // podía caerse. El hilo es de fondo y terminará solo.
        var terminado = _thread is null || _thread.Join(TimeSpan.FromSeconds(2));

        if (!terminado)
        {
            PiDF.App.Services.AppLog.Write("render.log", "el hilo de pintado no terminó a tiempo; se deja cerrar solo");
            return;
        }

        _cancellation.Dispose();
        _signal.Dispose();
    }
}
