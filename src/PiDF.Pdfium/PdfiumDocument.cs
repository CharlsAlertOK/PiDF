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

    /// <summary>Carga una página. La página debe liberarse antes que el documento.</summary>
    public PdfiumPage LoadPage(int pageIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        if (pageIndex < 0 || pageIndex >= PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var handle = PdfiumNative.FPDF_LoadPage(_document, pageIndex);
        return handle == 0
            ? throw new PdfiumException(PdfiumError.Page, $"No se pudo cargar la página {pageIndex + 1}.")
            : new PdfiumPage(handle, pageIndex);
    }

    private static PdfiumException CreateLoadException()
    {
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
