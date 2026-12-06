using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PiDF.App.Views;

/// <summary>Elige el color de la pluma, del marcador o del recuadro.</summary>
public partial class ColorPickerDialog : Window
{
    private static readonly string[] Paleta =
    [
        "#111111", "#37474F", "#E53935", "#FB8C00", "#FDD835", "#43A047",
        "#00ACC1", "#1E88E5", "#5E35B1", "#D81B60", "#8D6E63", "#FFFFFF",
        "#F8BBD0", "#FFE082", "#A5D6A7", "#90CAF9", "#B39DDB", "#FFAB91",
    ];

    public ColorPickerDialog(string colorActual, string queSePinta)
    {
        InitializeComponent();

        Title = $"Color de {queSePinta}";
        MessageText.Text = $"Elige el color de {queSePinta} y pulsa «Aplicar».";
        Color = Normalizar(colorActual) ?? "#111111";

        foreach (var color in Paleta)
        {
            var muestra = new Button
            {
                Width = 40,
                Height = 30,
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                ToolTip = color,
                Tag = color,
            };

            muestra.Click += (sender, _) =>
            {
                if (sender is Button { Tag: string elegido })
                {
                    Color = elegido;
                    HexBox.Text = elegido;
                    MostrarVistaPrevia();
                }
            };

            Palette.Children.Add(muestra);
        }

        HexBox.Text = Color;
        HexBox.TextChanged += (_, _) => MostrarVistaPrevia();
        MostrarVistaPrevia();
    }

    /// <summary>Color elegido, siempre en formato <c>#RRGGBB</c>.</summary>
    public string Color { get; private set; }

    private void MostrarVistaPrevia()
    {
        Preview.Background = Normalizar(HexBox.Text) is { } limpio
            ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(limpio))
            : Brushes.Transparent;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (Normalizar(HexBox.Text) is not { } limpio)
        {
            MessageText.Text = "Escribe un color como #E53935.";
            return;
        }

        Color = limpio;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>Devuelve el color en formato <c>#RRGGBB</c>, o <c>null</c> si no se entiende.</summary>
    private static string? Normalizar(string? texto)
    {
        var limpio = (texto ?? string.Empty).Trim().TrimStart('#');
        if (limpio.Length == 3)
        {
            limpio = string.Concat(limpio[0], limpio[0], limpio[1], limpio[1], limpio[2], limpio[2]);
        }

        if (limpio.Length == 8)
        {
            limpio = limpio[2..];
        }

        if (limpio.Length != 6)
        {
            return null;
        }

        foreach (var caracter in limpio)
        {
            if (!char.IsAsciiHexDigit(caracter))
            {
                return null;
            }
        }

        return "#" + limpio.ToUpper(CultureInfo.InvariantCulture);
    }
}
