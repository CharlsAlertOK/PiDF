using System.Globalization;
using System.Windows;

namespace PiDF.App.Views;

/// <summary>Pide el tamaño de un objeto de la página (una imagen, un texto, una forma).</summary>
public partial class ObjectSizeDialog : Window
{
    private readonly double _originalWidth;
    private readonly double _originalHeight;

    public ObjectSizeDialog(double width, double height)
    {
        InitializeComponent();

        _originalWidth = Math.Max(1, width);
        _originalHeight = Math.Max(1, height);

        Title = "Tamaño del objeto";
        MessageText.Text =
            "Escribe el tamaño que quieres que tenga. El objeto se estira desde su centro, "
            + "así que no se mueve de sitio.";

        WidthBox.Text = Math.Round(_originalWidth, 1).ToString("0.#", CultureInfo.CurrentCulture);
        HeightBox.Text = Math.Round(_originalHeight, 1).ToString("0.#", CultureInfo.CurrentCulture);

        // Al cambiar el ancho, el alto sigue solo mientras la proporción esté marcada.
        WidthBox.TextChanged += (_, _) => AjustarAlto();
        HeightBox.TextChanged += (_, _) => AjustarAncho();
    }

    public double NuevoAncho { get; private set; }

    public double NuevoAlto { get; private set; }

    private bool _ajustando;

    private void AjustarAlto()
    {
        if (_ajustando || KeepRatioBox.IsChecked != true || !TryRead(WidthBox.Text, out var ancho))
        {
            return;
        }

        _ajustando = true;
        try
        {
            HeightBox.Text = Math.Round(ancho * _originalHeight / _originalWidth, 1)
                .ToString("0.#", CultureInfo.CurrentCulture);
        }
        finally
        {
            _ajustando = false;
        }
    }

    private void AjustarAncho()
    {
        if (_ajustando || KeepRatioBox.IsChecked != true || !TryRead(HeightBox.Text, out var alto))
        {
            return;
        }

        _ajustando = true;
        try
        {
            WidthBox.Text = Math.Round(alto * _originalWidth / _originalHeight, 1)
                .ToString("0.#", CultureInfo.CurrentCulture);
        }
        finally
        {
            _ajustando = false;
        }
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (!TryRead(WidthBox.Text, out var ancho) || !TryRead(HeightBox.Text, out var alto))
        {
            MessageText.Text = "Escribe dos números mayores que cero.";
            return;
        }

        NuevoAncho = ancho;
        NuevoAlto = alto;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private static bool TryRead(string text, out double value)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            && double.IsFinite(value)
            && value > 0.1;
}
