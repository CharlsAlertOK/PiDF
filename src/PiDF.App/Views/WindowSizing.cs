using System.Windows;

namespace PiDF.App.Views;

/// <summary>
/// Ajusta el tamaño y la posición de una ventana al área de trabajo real, para que
/// nunca quede más grande que la pantalla (habitual con escalado al 150 %).
/// </summary>
internal static class WindowSizing
{
    public static void ClampToWorkArea(this Window window, double margin = 24)
    {
        var area = SystemParameters.WorkArea;

        var maxWidth = Math.Max(480, area.Width - margin);
        var maxHeight = Math.Max(360, area.Height - margin);

        if (window.Width > maxWidth || double.IsNaN(window.Width))
        {
            window.Width = maxWidth;
        }

        if (window.Height > maxHeight || double.IsNaN(window.Height))
        {
            window.Height = maxHeight;
        }

        window.Left = Math.Clamp(area.Left + ((area.Width - window.Width) / 2), area.Left, area.Right - window.Width);
        window.Top = Math.Clamp(area.Top + ((area.Height - window.Height) / 2), area.Top, area.Bottom - window.Height);
    }
}
