using PiDF.Pdfium;

namespace PiDF.App.Rendering;

/// <summary>Identifica una tesela concreta en la caché.</summary>
public readonly record struct PdfTileKey(int SessionId, int PageIndex, int ScaleMilli, int TileX, int TileY);

/// <summary>Petición de renderizado de una tesela.</summary>
public sealed class RenderRequest
{
    public required PdfTileKey Key { get; init; }

    public required int PageDeviceWidth { get; init; }

    public required int PageDeviceHeight { get; init; }

    public required int TileX { get; init; }

    public required int TileY { get; init; }

    public required int TileWidth { get; init; }

    public required int TileHeight { get; init; }

    public required double DpiScale { get; init; }

    /// <summary>
    /// La página que se está mirando va por delante de las miniaturas y de las páginas que
    /// solo se ven de refilón: si no, con un documento largo no llega nunca a pintarse.
    /// </summary>
    public bool Visible { get; init; }

    public PdfRenderOptions Options { get; init; } = PdfRenderOptions.Default;

    public int Stride => TileWidth * 4;
}

/// <summary>Resultado de un renderizado, ya congelado para poder cruzar hilos.</summary>
public sealed record RenderResult(PdfTileKey Key, System.Windows.Media.Imaging.BitmapSource Image);
