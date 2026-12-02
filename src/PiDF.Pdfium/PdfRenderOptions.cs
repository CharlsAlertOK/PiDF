namespace PiDF.Pdfium;

/// <summary>Opciones de renderizado de una página.</summary>
[Flags]
public enum PdfRenderOptions
{
    None = 0,

    /// <summary>Dibuja las anotaciones del documento. Sin esto el usuario no ve sus propios cambios.</summary>
    Annotations = 0x01,

    /// <summary>Suavizado subpíxel. Se desactiva en pantallas no RGB.</summary>
    LcdText = 0x02,

    /// <summary>Modo impresión: ignora anotaciones de la interfaz y respeta las marcas de impresión.</summary>
    Printing = 0x800,

    /// <summary>Valores adecuados para mostrar en pantalla.</summary>
    Default = Annotations | LcdText,
}
