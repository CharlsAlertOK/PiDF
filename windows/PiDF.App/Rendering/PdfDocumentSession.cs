using System.IO;
using System.Windows.Threading;
using PiDF.Pdfium;

namespace PiDF.App.Rendering;

/// <summary>Tamaño de una página en puntos PDF (1/72 de pulgada).</summary>
public readonly record struct PdfPageGeometry(double Width, double Height);

/// <summary>
/// Documento abierto: geometría de páginas, caché de teselas y el hilo de renderizado asociado.
/// </summary>
public sealed class PdfDocumentSession : IDisposable
{
    private static readonly TileCache SharedCache = new();
    private static int _nextId;

    private readonly PdfRenderWorker _worker;
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _textGate = new(1, 1);
    private readonly Dictionary<int, Task<PdfTextLayout>> _textLayouts = [];
    private readonly string? _password;
    private PdfiumDocument? _textDocument;
    private int _disposed;

    private PdfDocumentSession(
        string? filePath,
        byte[] content,
        string? password,
        IReadOnlyList<PdfPageGeometry> pages,
        Dispatcher dispatcher,
        int? reuseId = null)
    {
        // Al editar se reutiliza el mismo identificador para no perder las teselas de las
        // páginas que no han cambiado: solo se descarta la página tocada.
        Id = reuseId ?? Interlocked.Increment(ref _nextId);
        FilePath = filePath;
        Content = content;
        Pages = pages;
        _password = password;
        _dispatcher = dispatcher;
        _worker = new PdfRenderWorker(content, password);
        _worker.TileRendered += OnTileRendered;
        _worker.Failed += OnRenderFailed;
        _worker.Start();
    }

    public int Id { get; }

    /// <summary>Descarta las teselas de una página (cuando es la única que ha cambiado).</summary>
    public static void InvalidatePage(int sessionId, int pageIndex)
        => SharedCache.RemovePage(sessionId, pageIndex);

    /// <summary>Descarta todas las teselas de un documento.</summary>
    public static void InvalidateAll(int sessionId)
        => SharedCache.RemoveSession(sessionId);

    public string? FilePath { get; }

    /// <summary>Contenido del documento tal y como se abrió (o editado).</summary>
    public byte[] Content { get; }

    public IReadOnlyList<PdfPageGeometry> Pages { get; }

    /// <summary>Texto que contiene un objeto de la página, si es un objeto de texto.</summary>
    public string? GetObjectText(int pageIndex, int index)
    {
        try
        {
            using var document = PdfiumDocument.Load(Content, _password);

            if (pageIndex < 0 || pageIndex >= document.PageCount)
            {
                return null;
            }

            using var page = document.LoadPage(pageIndex);
            return PdfPageContent.GetTextOfObject(page, index);
        }
        catch (Exception exception) when (exception is PdfiumException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Lo que hay en un punto de la página: contenido, anotación o nada.</summary>
    public PdfStamping.PageHit FindHit(int pageIndex, double x, double y)
    {
        try
        {
            return PdfStamping.FindHit(Content, pageIndex, x, y, _password);
        }
        catch (Exception exception) when (exception is PdfiumException or InvalidOperationException or ArgumentException)
        {
            return default;
        }
    }

    /// <summary>Anotación (nota, comentario, resaltado…) que hay en un punto de la página.</summary>
    public PdfAnnotData? FindAnnotationAt(int pageIndex, double x, double y)
    {
        try
        {
            using var document = PdfiumDocument.Load(Content, _password);

            if (pageIndex < 0 || pageIndex >= document.PageCount)
            {
                return null;
            }

            using var page = document.LoadPage(pageIndex);
            return page.FindAnnotationAt(x, y);
        }
        catch (Exception exception) when (exception is PdfiumException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Quita la anotación que hay en un punto y devuelve el PDF resultante.</summary>
    public byte[]? RemoveAnnotationAt(int pageIndex, double x, double y)
    {
        try
        {
            using var document = PdfiumDocument.Load(Content, _password);

            if (pageIndex < 0 || pageIndex >= document.PageCount)
            {
                return null;
            }

            using var page = document.LoadPage(pageIndex);
            return page.RemoveAnnotationAt(x, y) ? document.SaveBytes() : null;
        }
        catch (Exception exception) when (exception is PdfiumException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    public int PageCount => Pages.Count;

    public string DisplayName => FilePath is null ? "Sin título" : Path.GetFileName(FilePath);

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
        return await OpenAsync(filePath, content, password, dispatcher, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public static async Task<PdfDocumentSession> OpenAsync(
        string? filePath,
        byte[] content,
        string? password,
        Dispatcher dispatcher,
        int? reuseId = null,
        CancellationToken cancellationToken = default)
    {
        var pages = await Task.Run(() => ReadGeometry(content, password, null, null).Pages, cancellationToken).ConfigureAwait(false);
        return new PdfDocumentSession(filePath, content, password, pages, dispatcher, reuseId);
    }

    /// <summary>
    /// Reabre el documento tras una edición reutilizando el identificador de la sesión
    /// anterior, para que las páginas que no han cambiado sigan pintadas. Devuelve también si
    /// el número de páginas sigue igual, que es lo que decide si se puede conservar la vista.
    /// </summary>
    public static async Task<(PdfDocumentSession Session, bool SameCount)> ReopenAsync(
        PdfDocumentSession previous,
        byte[] content,
        int? changedPage,
        CancellationToken cancellationToken = default)
    {
        var (pages, sameCount) = await Task
            .Run(() => ReadGeometry(content, previous._password, previous, changedPage), cancellationToken)
            .ConfigureAwait(false);

        var session = new PdfDocumentSession(
            previous.FilePath,
            content,
            previous._password,
            pages,
            previous._dispatcher,
            previous.Id);

        return (session, sameCount);
    }

    private static (List<PdfPageGeometry> Pages, bool SameCount) ReadGeometry(
        byte[] content,
        string? password,
        PdfDocumentSession? previous,
        int? changedPage)
    {
        using var document = PdfiumDocument.Load(content, password);

        var count = document.PageCount;
        var sameCount = previous is not null && previous.PageCount == count;
        var pages = new List<PdfPageGeometry>(count);

        for (var index = 0; index < count; index++)
        {
            // Al editar una sola página no hace falta volver a medir todas: basta con la que
            // ha cambiado. En un documento largo eso ahorra recorrer el archivo entero.
            if (sameCount && changedPage is int only && only != index)
            {
                pages.Add(previous!.Pages[index]);
                continue;
            }

            var (width, height) = document.GetPageSize(index);
            pages.Add(new PdfPageGeometry(width, height));
        }

        return (pages, sameCount);
    }

    public static bool TryGetTile(PdfTileKey key, out System.Windows.Media.Imaging.BitmapSource image)
        => SharedCache.TryGet(key, out image);

    public void RequestTile(RenderRequest request) => _worker.Enqueue(request);

    /// <summary>
    /// Texto de una página, extraído en segundo plano. Se guarda en caché por página
    /// porque la extracción recorre todos los caracteres.
    /// </summary>
    public Task<PdfTextLayout> GetTextLayoutAsync(int pageIndex)
    {
        if (pageIndex < 0 || pageIndex >= PageCount)
        {
            return Task.FromResult(PdfTextLayout.Empty);
        }

        lock (_textLayouts)
        {
            if (!_textLayouts.TryGetValue(pageIndex, out var pending))
            {
                pending = LoadTextLayoutAsync(pageIndex);
                _textLayouts[pageIndex] = pending;
            }

            return pending;
        }
    }

    /// <summary>Busca texto en todo el documento, en segundo plano.</summary>
    public async Task<IReadOnlyList<PdfSearchHit>> SearchAsync(
        string query,
        bool matchCase = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(query))
        {
            return [];
        }

        var hits = new List<PdfSearchHit>();

        for (var pageIndex = 0; pageIndex < PageCount; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var layout = await GetTextLayoutAsync(pageIndex).ConfigureAwait(false);
            foreach (var match in layout.Find(query, matchCase))
            {
                hits.Add(new PdfSearchHit(pageIndex, match));
            }
        }

        return hits;
    }

    private async Task<PdfTextLayout> LoadTextLayoutAsync(int pageIndex)
    {
        await _textGate.WaitAsync().ConfigureAwait(false);

        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return PdfTextLayout.Empty;
            }

            _textDocument ??= PdfiumDocument.Load(Content, _password);
            return _textDocument.GetTextLayout(pageIndex);
        }
        catch (PdfiumException)
        {
            return PdfTextLayout.Empty;
        }
        finally
        {
            _textGate.Release();
        }
    }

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
        => Dispose(keepTiles: false);

    /// <summary>
    /// Cierra la sesión. Con <paramref name="keepTiles"/> no se borran las teselas: es lo que
    /// se hace al editar, porque la sesión nueva reutiliza el mismo identificador y las
    /// páginas que no han cambiado siguen sirviendo.
    /// </summary>
    public void Dispose(bool keepTiles)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _worker.TileRendered -= OnTileRendered;
        _worker.Failed -= OnRenderFailed;
        _worker.Dispose();

        if (!keepTiles)
        {
            InvalidateAll(Id);
        }

        // La extracción de texto puede estar en marcha en otro hilo: se espera antes
        // de liberar el documento para no usar un identificador nativo cerrado.
        _textGate.Wait();
        try
        {
            _textDocument?.Dispose();
            _textDocument = null;
        }
        finally
        {
            _textGate.Release();
        }
    }
}
