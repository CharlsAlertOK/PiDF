namespace PiDF.Ocr;

/// <summary>
/// Una palabra reconocida. La caja va en píxeles de la imagen analizada, con el origen
/// arriba a la izquierda, que es como miden los motores de OCR.
/// </summary>
/// <param name="Confidence">Confianza del motor entre 0 y 1. Cero si el motor no la da.</param>
public readonly record struct OcrWord(
    string Text,
    double Left,
    double Top,
    double Width,
    double Height,
    double Confidence = 0);

/// <summary>Lo que devuelve un motor de OCR para una imagen.</summary>
/// <param name="Text">Texto completo, con saltos de línea entre renglones.</param>
/// <param name="Words">Palabras sueltas con su posición, para la capa de texto.</param>
public sealed record OcrResult(string Text, IReadOnlyList<OcrWord> Words)
{
    /// <summary>Resultado vacío: no se reconoció nada.</summary>
    public static OcrResult Empty { get; } = new(string.Empty, []);
}

/// <summary>
/// Un motor de reconocimiento de texto. La imagen llega en BGRA de 32 bits, que es lo que
/// entrega el renderizador de PDFium, así que no hay que convertir nada entre medias.
/// </summary>
public interface IOcrEngine : IDisposable
{
    /// <summary>Nombre del motor, para mostrarlo en la aplicación.</summary>
    string Name { get; }

    /// <summary>Reconoce el texto de una imagen.</summary>
    /// <param name="bgra">Píxeles en orden B, G, R, A.</param>
    OcrResult Recognize(byte[] bgra, int width, int height, CancellationToken cancellationToken = default);
}
