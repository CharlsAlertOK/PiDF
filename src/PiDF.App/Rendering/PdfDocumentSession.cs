using System.IO;
using System.Windows.Threading;
using PiDF.Pdfium;

namespace PiDF.App.Rendering;

/// <summary>TamaÃ±o de una pÃ¡gina en puntos PDF (1/72 de pulgada).</summary>
public readonly record struct PdfPageGeometry(double Width, double Height);

/// <summary>
/// Documento abierto: geometrÃ­a de pÃ¡ginas, cachÃ© de teselas y el hilo de renderizado asociado.
/// </summary>
public sealed class PdfDocumentSession : IDisposable
{
    private static readonly TileCache SharedCache = new();
    private static int _nextId;

    private readonly PdfRenderWorker _worker;
    private readonly Dispatcher _dispatcher;
    private int _disposed;

    private PdfDocumentSession(
        string? filePath,
        byte[] content,
        string? password,
        IReadOnlyList<PdfPageGeometry> pages,
        Dispatcher dispatcher)
    {
        Id = Interlocked.Increment(ref _nextId);
        FilePath = filePath;
        Content = content;
        Pages = pages;
        _dispatcher = dispatcher;
        _worker = new PdfRenderWorker(content, password);
        _worker.TileRendered += OnTileRendered;
        _worker.Failed += OnRenderFailed;
        _worker.Start();
    }

    public int Id { get; }

    public string? FilePath { get; }

    /// <summary>Contenido del documento tal y como se abrió (o editado).</summary>
    public byte[] Content { get; }

    public IReadOnlyList<PdfPageGeometry> Pages { get; }

    public int PageCount => Pages.Count;

    public string DisplayName => FilePath is null ? "Sin tÃ­tulo" : Path.GetFileName(FilePath);

    /// <summary>Se invoca en el hilo de interfaz.</summary>
    public event EventHandler<RenderResult>? TileRendered;

    public event EventHandler<Exception>? RenderFailed;

    public static async Task<PdfDocumentSession> OpenAsync(
        string filePath,
        string? password,
        Dispatcher dispatcher,
        CancellationToken cancellationToken = default)
    {
        var content = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
        return await OpenAsync(filePath, content, password, dispatcher, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<PdfDocumentSession> OpenAsync(
        string? filePath,
        byte[] content,
        string? password,
        Dispatcher dispatcher,
        CancellationToken cancellationToken = default)
    {
        var pages = await Task.Run(() => ReadGeometry(content, password), cancellationToken).ConfigureAwait(false);
        return new PdfDocumentSession(filePath, content, password, pages, dispatcher);
    }

    private static List<PdfPageGeometry> ReadGeometry(byte[] content, string? password)
    {
        using var document = PdfiumDocument.Load(content, password);

        var pages = new List<PdfPageGeometry>(document.PageCount);
        for (var index = 0; index < document.PageCount; index++)
        {
            var (width, height) = document.GetPageSize(index);
            pages.Add(new PdfPageGeometry(width, height));
        }

        return pages;
    }

    public static bool TryGetTile(PdfTileKey key, out System.Windows.Media.Imaging.BitmapSource image)
        => SharedCache.TryGet(key, out image);

    public void RequestTile(RenderRequest request) => _worker.Enqueue(request);

    private void OnTileRendered(object? sender, RenderResult result)
    {
        _dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            SharedCache.Add(result.Key, result.Image);
            TileRendered?.Invoke(this, result);
        });
    }

    private void OnRenderFailed(object? sender, Exception exception)
    {
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (Volatile.Read(ref _disposed) == 0)
            {
                RenderFailed?.Invoke(this, exception);
            }
        });
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _worker.TileRendered -= OnTileRendered;
        _worker.Failed -= OnRenderFailed;
        _worker.Dispose();
        SharedCache.RemoveSession(Id);
    }
}
