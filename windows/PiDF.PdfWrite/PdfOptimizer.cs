using PdfSharp.Pdf.IO;

namespace PiDF.PdfWrite;

/// <summary>
/// Reescribe el documento desde cero: se queda solo con los objetos que se usan, comprime los
/// flujos de contenido y unifica la estructura. Es lo que quita la grasa que dejan las apps al
/// editar un PDF muchas veces (objetos huérfanos, revisiones antiguas, fuentes repetidas).
/// </summary>
public static class PdfOptimizer
{
    /// <summary>
    /// Devuelve una copia limpia del PDF. No cambia lo que se ve, solo lo que pesa.
    /// </summary>
    /// <returns>El PDF limpio y cuántos bytes se han ahorrado.</returns>
    public static byte[] Rewrite(byte[] pdf, out long savedBytes, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        using var entrada = new MemoryStream(pdf, writable: false);
        using var documento = PdfReader.Open(entrada, password, PdfDocumentOpenMode.Modify);

        documento.Options.CompressContentStreams = true;
        documento.Options.NoCompression = false;

        using var salida = new MemoryStream();
        documento.Save(salida, closeStream: false);

        var resultado = salida.ToArray();
        savedBytes = pdf.Length - resultado.Length;
        return resultado;
    }
}
