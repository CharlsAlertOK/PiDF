namespace PiDF.Labels;

/// <summary>Ajustes del detector de etiquetas.</summary>
public sealed class LabelDetectionOptions
{
    /// <summary>Tamaño de etiqueta que se busca. Determina la proporción que debe tener el recorte.</summary>
    public LabelSize LabelSize { get; set; } = LabelSize.FourBySix;

    /// <summary>
    /// Tolerancia de proporción aceptada antes de ajustar. 0.08 significa ±8 %.
    /// </summary>
    public double AspectTolerance { get; set; } = 0.08;

    /// <summary>Margen en puntos que se añade alrededor del contenido.</summary>
    /// <remarks>
    /// El valor por omisión es cero: así una etiqueta impresa a tamaño natural se
    /// extrae a escala 1:1 y los códigos de barras no se reescalan.
    /// </remarks>
    public double Margin { get; set; }

    /// <summary>
    /// Último recurso: aceptar un bloque de contenido solo porque su proporción se
    /// parece a la de la etiqueta. Está desactivado por omisión porque confunde
    /// páginas de texto con etiquetas.
    /// </summary>
    public bool EnableWindowFallback { get; set; }

    /// <summary>Resolución del análisis. 100 ppp es suficiente y muy rápido.</summary>
    public double AnalysisDpi { get; set; } = 100;

    /// <summary>
    /// Un píxel se considera tinta si su gris es menor que este valor.
    /// </summary>
    public byte InkThreshold { get; set; } = 245;

    /// <summary>
    /// Umbral más exigente que <see cref="InkThreshold"/>, usado solo para agrupar el
    /// contenido en bloques conectados. Las marcas de agua y los fondos claros son
    /// grises: si contaran, unirían la etiqueta con el resto de la hoja y se perdería
    /// su proporción.
    /// </summary>
    public byte StructureThreshold { get; set; } = 160;

    /// <summary>Separación mínima (en pulgadas) entre etiquetas para dividir la hoja.</summary>
    public double GutterInches { get; set; } = 0.12;

    /// <summary>Lado mínimo de una etiqueta en puntos (evita detectar marcas pequeñas).</summary>
    public double MinimumSidePoints { get; set; } = 72;

    /// <summary>Ocupación mínima de tinta dentro del recorte para aceptar el candidato.</summary>
    public double MinimumInkCoverage { get; set; } = 0.004;

    /// <summary>
    /// Activa la detección por bloques de contenido conectados. Es la que funciona
    /// cuando la página tiene marcas de agua o contenido suelto alrededor.
    /// </summary>
    public bool EnableBlockDetection { get; set; } = true;

    /// <summary>Dilatación aplicada al mapa de tinta para unir el contenido de un bloque (píxeles).</summary>
    public int BlockDilationPixels { get; set; } = 4;

    /// <summary>Densidad mínima de tinta dentro del bloque para considerarlo contenido real.</summary>
    public double MinimumBlockDensity { get; set; } = 0.02;

    /// <summary>
    /// Proporción máxima de tinta de la página que puede quedar fuera de las etiquetas.
    /// </summary>
    /// <remarks>
    /// Una hoja de etiquetas es un soporte casi vacío con las etiquetas encima: toda su
    /// tinta está dentro de los recortes. Un documento (texto a columnas, cabeceras,
    /// pies) reparte la tinta por toda la página, así que deja mucho fuera. Con 0,35 se
    /// descartan los documentos sin renunciar a logotipos o notas sueltas al margen.
    /// </remarks>
    public double MaximumOutsideInkRatio { get; set; } = 0.35;

    /// <summary>
    /// Exige que el tamaño del contenido se parezca al de la etiqueta buscada.
    /// Evita confundir el bloque de texto de una página A4 con una etiqueta 4×6.
    /// </summary>
    public bool PreferNaturalSize { get; set; } = true;

    /// <summary>Factor de tolerancia de tamaño cuando <see cref="PreferNaturalSize"/> está activo.</summary>
    public double SizeTolerance { get; set; } = 1.5;

    /// <summary>Si la página supera este tamaño de píxeles se reduce la resolución de análisis.</summary>
    public int MaximumAnalysisPixels { get; set; } = 4_000_000;
}
