using PiDF.Labels;
using System.Printing;

namespace PiDF.Printing;

/// <summary>Opciones de impresión.</summary>
public sealed class PrintOptions
{
    /// <summary>Impresora destino. Vacío usa la predeterminada de Windows.</summary>
    public string? PrinterName { get; set; }

    /// <summary>
    /// Configuración elegida en el diálogo de Windows (papel, orientación, copias…).
    /// Si se indica, se usa tal cual en lugar de la que se deduce de la página.
    /// </summary>
    public PrintTicket? Ticket { get; set; }

    /// <summary>
    /// Tamaño de etiqueta al que ajustar cada página. Si es <c>null</c> se usa el
    /// tamaño real de la página del PDF.
    /// </summary>
    public LabelSize? LabelSize { get; set; }

    /// <summary>Resolución de rasterizado. 300 ppp es suficiente para etiquetas.</summary>
    public double Dpi { get; set; } = 300;

    public int Copies { get; set; } = 1;

    /// <summary>Nombre del trabajo que verá el usuario en la cola de impresión.</summary>
    public string? DocumentName { get; set; }

    /// <summary>Contraseña del PDF, si está protegido.</summary>
    public string? Password { get; set; }

    /// <summary>Si es verdadero se muestra el diálogo de impresión de Windows.</summary>
    public bool ShowDialog { get; set; }

    /// <summary>Marca de agua de depuración: imprime el nombre del archivo al pie.</summary>
    public bool PrintFileNameFooter { get; set; }

    /// <summary>Rotar la página si la orientación no coincide con la del papel.</summary>
    public bool AutoRotate { get; set; } = true;
}
