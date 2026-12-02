using System.IO;
using System.Windows.Media.Imaging;

namespace PiDF.App.Labels;

/// <summary>Convierte PNG en memoria a mapas de bits de WPF congelados.</summary>
internal static class PngImage
{
    public static BitmapSource FromBytes(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
