using System.Runtime.InteropServices;
using PiDF.Pdfium.Interop;

namespace PiDF.Pdfium;

/// <summary>
/// Documento PDF cargado en el motor. No es seguro para uso concurrente:
/// use una instancia por hilo (el motor lo requiere explícitamente).
/// </summary>
public sealed unsafe class PdfiumDocument : IDisposable
{
    private nint _document;
    private nint _buffer;
    private int _disposed;

    private PdfiumDocument(nint document, nint buffer)
    {
        _document = document;
        _buffer = buffer;
    }

    /// <summary>Carga un documento desde memoria. El búfer se copia a memoria no administrada.</summary>
    public static PdfiumDocument Load(ReadOnlySpan<byte> content, string? password = null)
    {
        PdfiumLibrary.EnsureInitialized();

        if (content.IsEmpty)
        {
            throw new PdfiumException(PdfiumError.Format, "El documento está vacío.");
        }

        var buffer = (nint)NativeMemory.Alloc((nuint)content.Length);
        try
        {
            content.CopyTo(new Span<byte>((void*)buffer, content.Length));

            nint passwordHandle = 0;
            try
            {
                if (!string.IsNullOrEmpty(password))
                {
                    passwordHandle = (nint)Marshal.StringToCoTaskMemUTF8(password);
                }

                var document = PdfiumNative.FPDF_LoadMemDocument64(buffer, (nuint)content.Length, passwordHandle);
                if (document == 0)
                {
                    throw CreateLoadException();
                }

                return new PdfiumDocument(document, buffer);
            }
            finally
            {
                if (passwordHandle != 0)
                {
                    Marshal.FreeCoTaskMem(passwordHandle);
                }
            }
        }
        catch
        {
            NativeMemory.Free((void*)buffer);
            throw;
        }
    }

    /// <summary>Carga un documento desde un archivo.</summary>
    public static PdfiumDocument LoadFile(string path, string? password = null)
        => Load(File.ReadAllBytes(path), password);

    /// <summary>Crea un documento vacío.</summary>
    public static PdfiumDocument CreateNew()
    {
        PdfiumLibrary.EnsureInitialized();

        var document = PdfiumNative.FPDF_CreateNewDocument();
        return document == 0
            ? throw new PdfiumException(PdfiumError.Internal, "No se pudo crear un documento vacío.")
            : new PdfiumDocument(document, 0);
    }

    /// <summary>
    /// Añade una página en blanco al final del documento y la devuelve abierta.
    /// </summary>
    public PdfiumPage AppendBlankPage(double width, double height)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);

        var handle = PdfiumNative.FPDFPage_New(_document, PageCount, width, height);

        return handle == 0
            ? throw new PdfiumException(PdfiumError.Page, "No se pudo crear la página en blanco.")
            : new PdfiumPage(handle, PageCount - 1, _document);
    }

    /// <summary>
    /// Copia páginas de otro documento al final de este, en el orden indicado.
    /// Devuelve el índice de la primera página insertada.
    /// </summary>
    public int ImportPages(PdfiumDocument source, IReadOnlyList<int> pageIndices, int insertAt = -1)    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (pageIndices.Count == 0)
        {
            return PageCount;
        }

        var target = insertAt < 0 ? PageCount : insertAt;
        var indices = new int[pageIndices.Count];
        for (var index = 0; index < indices.Length; index++)
        {
            indices[index] = pageIndices[index];
        }

        bool imported;
        fixed (int* pointer = indices)
        {
            imported = PdfiumNative.FPDF_ImportPagesByIndex(
                _document,
                source._document,
                pointer,
                (uint)indices.Length,
                target);
        }

        return imported
            ? target
            : throw new PdfiumException(PdfiumError.Internal, "No se pudieron importar las páginas.");
    }

    /// <summary>Guarda el documento completo (sin actualización incremental).</summary>
    public void Save(Stream destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var writer = PdfiumNative.CreateFileWrite(destination, out var handle);
        try
        {
            if (!PdfiumNative.FPDF_SaveAsCopy(_document, (nint)writer, PdfiumNative.FPDF_NO_INCREMENTAL))
            {
                throw new PdfiumException(PdfiumError.Internal, "PDFium no pudo guardar el documento.");
            }
        }
        finally
        {
            PdfiumNative.FreeFileWrite(writer, handle);
        }
    }

    /// <summary>Guarda el documento en un archivo.</summary>
    public void SaveTo(string path)
    {
        using var stream = File.Create(path);
        Save(stream);
    }

    /// <summary>Guarda el documento en memoria.</summary>
    public byte[] SaveBytes()
    {
        using var stream = new MemoryStream();
        Save(stream);
        return stream.ToArray();
    }

    public int PageCount
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return PdfiumNative.FPDF_GetPageCount(_document);
        }
    }

    /// <summary>Tamaño de página en puntos PDF (1/72 de pulgada).</summary>
    public (double Width, double Height) GetPageSize(int pageIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (pageIndex < 0 || pageIndex >= PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        if (PdfiumNative.FPDF_GetPageSizeByIndex(_document, pageIndex, out var width, out var height) == 0)
        {
            throw new PdfiumException(PdfiumError.Page, $"No se pudo leer el tamaño de la página {pageIndex + 1}.");
        }

        return (width, height);
    }

    /// <summary>
    /// Lee los metadatos del documento (título, autor, asunto…). Devuelve el valor que
    /// corresponda a cada etiqueta estándar de PDF.
    /// </summary>
    public IReadOnlyDictionary<string, string> GetMetadata()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Title"] = ReadMeta("Title"),
            ["Author"] = ReadMeta("Author"),
            ["Subject"] = ReadMeta("Subject"),
            ["Keywords"] = ReadMeta("Keywords"),
            ["Creator"] = ReadMeta("Creator"),
            ["Producer"] = ReadMeta("Producer"),
            ["CreationDate"] = ReadMeta("CreationDate"),
            ["ModDate"] = ReadMeta("ModDate"),
        };

        return result;
    }

    private string ReadMeta(string tag)
    {
        var length = PdfiumNative.FPDF_GetMetaText(_document, tag, 0, 0);
        if (length <= 2)
        {
            return string.Empty;
        }

        var buffer = new char[length / 2];
        fixed (char* pointer = buffer)
        {
            var copied = PdfiumNative.FPDF_GetMetaText(_document, tag, (nint)pointer, length);
            return copied <= 2
                ? string.Empty
                : new string(buffer, 0, (int)(copied / 2) - 1).Trim();
        }
    }

    /// <summary>Carga una página. La página debe liberarse antes que el documento.</summary>
    public PdfiumPage LoadPage(int pageIndex)    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (pageIndex < 0 || pageIndex >= PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var handle = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        return handle == 0
            ? throw new PdfiumException(PdfiumError.Page, $"No se pudo cargar la página {pageIndex + 1}.")
            : new PdfiumPage(handle, pageIndex, _document);
    }

    /// <summary>Extrae el texto de una página, con los recuadros de cada carácter.</summary>
    public PdfTextLayout GetTextLayout(int pageIndex)
    {
        using var page = LoadPage(pageIndex);
        using var text = page.OpenText();
        return text.CreateLayout();
    }

    /// <summary>
    /// Busca texto en todo el documento. La comparación ignora mayúsculas salvo que
    /// se indique lo contrario.
    /// </summary>
    public IReadOnlyList<PdfSearchHit> Search(
        string query,
        bool matchCase = false,
        bool wholeWord = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(query);

        var hits = new List<PdfSearchHit>();
        var count = PageCount;

        for (var pageIndex = 0; pageIndex < count; pageIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var layout = GetTextLayout(pageIndex);
            foreach (var match in layout.Find(query, matchCase, wholeWord))
            {
                hits.Add(new PdfSearchHit(pageIndex, match));
            }
        }

        return hits;
    }

    private static PdfiumException CreateLoadException()    {
        var error = (PdfiumError)PdfiumNative.FPDF_GetLastError();
        var message = error switch
        {
            PdfiumError.Password => "El documento está protegido con contraseña.",
            PdfiumError.Format => "El archivo no es un PDF válido o está dañado.",
            PdfiumError.File => "No se pudo acceder al archivo.",
            PdfiumError.Security => "El documento usa una protección de seguridad no admitida.",
            _ => "PDFium no pudo abrir el documento.",
        };

        return new PdfiumException(error, message);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_document != 0)
        {
            PdfiumNative.FPDF_CloseDocument(_document);
            _document = 0;
        }

        if (_buffer != 0)
        {
            NativeMemory.Free((void*)_buffer);
            _buffer = 0;
        }
    }
}
