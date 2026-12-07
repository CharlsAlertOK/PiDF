using System.Windows.Media.Imaging;

namespace PiDF.App.Rendering;

/// <summary>
/// Caché LRU de teselas ya renderizadas, con presupuesto de memoria.
/// Las imágenes están congeladas, así que pueden leerse desde cualquier hilo.
/// </summary>
internal sealed class TileCache
{
    private readonly record struct Entry(PdfTileKey Key, BitmapSource Image, long Size);

    private readonly Dictionary<PdfTileKey, LinkedListNode<Entry>> _index = new();
    private readonly LinkedList<Entry> _lru = new();
    private readonly object _gate = new();
    private readonly long _budgetBytes;
    private long _currentBytes;

    public TileCache(long budgetBytes = 320L * 1024 * 1024) => _budgetBytes = budgetBytes;

    public bool TryGet(PdfTileKey key, out BitmapSource image)
    {
        lock (_gate)
        {
            if (!_index.TryGetValue(key, out var node))
            {
                image = null!;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            image = node.Value.Image;
            return true;
        }
    }

    public void Add(PdfTileKey key, BitmapSource image)
    {
        var size = (long)image.PixelWidth * image.PixelHeight * 4;

        lock (_gate)
        {
            if (_index.TryGetValue(key, out var existing))
            {
                _lru.Remove(existing);
                _currentBytes -= existing.Value.Size;
                _index.Remove(key);
            }

            var node = _lru.AddFirst(new Entry(key, image, size));
            _index[key] = node;
            _currentBytes += size;

            while (_currentBytes > _budgetBytes && _lru.Last is { } last)
            {
                _lru.RemoveLast();
                _index.Remove(last.Value.Key);
                _currentBytes -= last.Value.Size;
            }
        }
    }

    /// <summary>Descarta las teselas de una página concreta de un documento.</summary>
    public void RemovePage(int sessionId, int pageIndex)
    {
        lock (_gate)
        {
            var node = _lru.First;
            while (node is not null)
            {
                var next = node.Next;

                if (node.Value.Key.SessionId == sessionId && node.Value.Key.PageIndex == pageIndex)
                {
                    _lru.Remove(node);
                    _index.Remove(node.Value.Key);
                    _currentBytes -= node.Value.Size;
                }

                node = next;
            }
        }
    }

    /// <summary>Descarta las teselas de un documento (al cerrarlo).</summary>
    public void RemoveSession(int sessionId)
    {
        lock (_gate)
        {
            var node = _lru.First;
            while (node is not null)
            {
                var next = node.Next;
                if (node.Value.Key.SessionId == sessionId)
                {
                    _lru.Remove(node);
                    _index.Remove(node.Value.Key);
                    _currentBytes -= node.Value.Size;
                }

                node = next;
            }
        }
    }
}
