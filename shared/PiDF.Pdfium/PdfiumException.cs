namespace PiDF.Pdfium;

/// <summary>Códigos de error devueltos por <c>FPDF_GetLastError</c>.</summary>
public enum PdfiumError
{
    Success = 0,
    Unknown = 1,
    File = 2,
    Format = 3,
    Password = 4,
    Security = 5,
    Page = 6,

    /// <summary>No es un código de PDFium: el archivo no pudo cargarse por otra razón.</summary>
    Internal = 255,
}

/// <summary>Error producido por el motor PDF.</summary>
public sealed class PdfiumException : Exception
{
    public PdfiumException(PdfiumError error, string message, Exception? innerException = null)
        : base(message, innerException)
        => Error = error;

    public PdfiumError Error { get; }

    public bool IsPasswordError => Error == PdfiumError.Password;
}
