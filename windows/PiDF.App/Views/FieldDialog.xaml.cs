using System.Globalization;
using System.Windows;
using PiDF.PdfWrite;

namespace PiDF.App.Views;

/// <summary>
/// Pide qué campos se crean en la zona marcada: texto, una casilla, varias opciones o una
/// firma. Todo se coloca dentro de la zona, en columna o en fila.
/// </summary>
public partial class FieldDialog : Window
{
    public FieldDialog(double width, double height, string suggestedName)
    {
        InitializeComponent();

        NameInput.Text = suggestedName;
        SizeText.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Zona marcada: {width:0} × {height:0} pt. Los campos se crean dentro de esa zona.");

        Loaded += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };

        KindInput.SelectionChanged += (_, _) => UpdateKind();
        UpdateKind();
    }

    /// <summary>Nombre base del campo, sin espacios.</summary>
    public string FieldName => NameInput.Text.Trim();

    /// <summary>Tipo elegido.</summary>
    public PdfFieldKind Kind =>
        (KindInput.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() switch
        {
            "check" => PdfFieldKind.CheckBox,
            "sign" => PdfFieldKind.Signature,
            _ => PdfFieldKind.Text,
        };

    /// <summary>Valor inicial del campo de texto, o <c>null</c>.</summary>
    public string? Value => ValueInput.Text.Trim().Length > 0 ? ValueInput.Text.Trim() : null;

    /// <summary>Opciones escritas para las casillas, separadas por comas o líneas.</summary>
    public IReadOnlyList<string> Options => OptionsInput.Text
        .Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>Si las casillas van una debajo de otra en vez de una al lado de otra.</summary>
    public bool StackVertically => DirectionInput.SelectedIndex == 0;

    /// <summary>
    /// Construye los campos que hay que escribir, ya colocados dentro de la zona marcada
    /// (coordenadas del PDF, con la Y hacia arriba).
    /// </summary>
    public IReadOnlyList<PdfFieldDefinition> BuildFields(double left, double bottom, double width, double height)
    {
        var campos = new List<PdfFieldDefinition>();
        var nombre = FieldName.Length == 0 ? "campo" : FieldName;

        if (Kind != PdfFieldKind.CheckBox || Options.Count == 0)
        {
            var valor = Kind switch
            {
                PdfFieldKind.CheckBox => "true",
                PdfFieldKind.Signature => null,
                _ => Value,
            };

            campos.Add(new PdfFieldDefinition(
                nombre,
                Kind,
                left,
                bottom,
                left + width,
                bottom + height,
                valor));

            return campos;
        }

        // Varias opciones: cada una es una casilla, repartidas en columna o en fila.
        var total = Options.Count;
        var paso = StackVertically ? height / total : width / total;

        for (var index = 0; index < total; index++)
        {
            var opcion = Options[index];
            var sufijo = new string(opcion.Where(char.IsLetterOrDigit).ToArray());
            if (sufijo.Length == 0)
            {
                sufijo = (index + 1).ToString(CultureInfo.InvariantCulture);
            }

            var izquierda = StackVertically ? left : left + (paso * index);
            var abajo = StackVertically ? bottom + (height - (paso * (index + 1))) : bottom;

            var ancho = StackVertically ? Math.Min(width, Math.Max(14, paso)) : Math.Max(14, paso);
            var alto = StackVertically ? Math.Max(14, paso) : Math.Min(height, 18);

            campos.Add(new PdfFieldDefinition(
                $"{nombre}_{sufijo}",
                PdfFieldKind.CheckBox,
                izquierda,
                abajo,
                izquierda + ancho,
                abajo + alto,
                null));
        }

        return campos;
    }

    private void UpdateKind()
    {
        var tipo = Kind;

        ValuePanel.Visibility = tipo == PdfFieldKind.Text ? Visibility.Visible : Visibility.Collapsed;
        OptionsPanel.Visibility = tipo == PdfFieldKind.CheckBox ? Visibility.Visible : Visibility.Collapsed;
        DirectionPanel.Visibility = tipo == PdfFieldKind.CheckBox ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (FieldName.Length == 0)
        {
            NameInput.Focus();
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
