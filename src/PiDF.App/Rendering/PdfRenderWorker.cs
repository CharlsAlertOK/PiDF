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

        // Si la cola crece demasiado es que el usuario cambió de vista: lo pendiente ya no sirve.
        if (_queue.Count > MaxQueuedRequests)
        {
            while (_queue.TryDequeue(out _))
            {
                _signal.Wait(0);
            }
        }

        _queue.Enqueue(request);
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
                if (!_queue.TryDequeue(out var request))
                {
                    try
                    {
                        _signal.Wait(_cancellation.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    continue;
                }

                try
                {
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
                }
                catch (PdfiumException exception)
                {
                    Failed?.Invoke(this, exception);
                }
            }
        }
        catch (PdfiumException exception)
        {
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
        _signal.Release();
        _thread?.Join(TimeSpan.FromSeconds(2));
        _cancellation.Dispose();
        _signal.Dispose();
    }
}
