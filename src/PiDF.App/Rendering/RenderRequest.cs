using PiDF.Pdfium;

namespace PiDF.App.Rendering;

/// <summary>Identifica una tesela concreta en la cachÃ©.</summary>
public readonly record struct PdfTileKey(int SessionId, int PageIndex, int ScaleMilli, int TileX, int TileY);

/// <summary>PeticiÃ³n de renderizado de una tesela.</summary>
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

    public PdfRenderOptions Options { get; init; } = PdfRenderOptions.Default;

    public int Stride => TileWidth * 4;
}

/// <summary>Resultado de un renderizado, ya congelado para poder cruzar hilos.</summary>
public sealed record RenderResult(PdfTileKey Key, System.Windows.Media.Imaging.BitmapSource Image);
