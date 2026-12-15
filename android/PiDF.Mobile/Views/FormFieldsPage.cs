using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Rellena un formulario AcroForm: un renglón por campo con lo que ya tiene escrito. Al aceptar
/// devuelve solo los campos que cambian, para no tocar el resto del documento.
/// </summary>
public sealed class FormFieldsPage : ContentPage
{
    private readonly List<(string Nombre, string Original, Func<string> Leer)> _campos = [];
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> _resultado = new();
    private bool _cerrando;

    public FormFieldsPage(string nombre, IReadOnlyList<PdfFormField> campos)
    {
        Title = "Rellenar";
        BackgroundColor = Color.FromArgb("#0D1117");

        var lista = new VerticalStackLayout { Padding = 14, Spacing = 14 };

        // Un mismo campo puede aparecer en varias páginas: se edita una sola vez.
        foreach (var campo in campos.GroupBy(c => c.Name, StringComparer.Ordinal).Select(g => g.First()))
        {
            lista.Add(Fila(campo));
        }

        var aceptar = new Button
        {
            Text = "Aplicar los cambios",
            BackgroundColor = Color.FromArgb("#2F81F7"),
            TextColor = Colors.White,
            CornerRadius = 10,
            Margin = new Thickness(0, 8, 0, 0),
        };
        aceptar.Clicked += async (_, _) => await AceptarAsync();

        var cancelar = new Button
        {
            Text = "Cancelar",
            BackgroundColor = Colors.Transparent,
            TextColor = Color.FromArgb("#A7B0BC"),
        };
        cancelar.Clicked += async (_, _) => await CerrarAsync(null);

        lista.Add(aceptar);
        lista.Add(cancelar);

        Content = new ScrollView { Content = lista };
    }

    /// <summary>Valores cambiados, o <c>null</c> si se cancela.</summary>
    public Task<IReadOnlyDictionary<string, string>?> Result => _resultado.Task;

    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        if (!_cerrando)
        {
            _resultado.TrySetResult(null);
        }
    }

    private VerticalStackLayout Fila(PdfFormField campo)
    {
        var titulo = new Label
        {
            Text = string.IsNullOrWhiteSpace(campo.Name) ? campo.KindName : $"{campo.Name}  ·  {campo.KindName}",
            FontSize = 12,
            TextColor = Color.FromArgb("#A7B0BC"),
        };

        var caja = new VerticalStackLayout { Spacing = 4, Children = { titulo } };

        if (!campo.CanEdit)
        {
            caja.Add(new Label
            {
                Text = campo.Kind == PdfFormFieldKind.Signature
                    ? "Este campo se firma aparte, con «Más → Firmar»."
                    : "Este campo no se puede escribir desde aquí.",
                FontSize = 11,
                TextColor = Color.FromArgb("#6E7781"),
            });

            return caja;
        }

        if (campo.Kind == PdfFormFieldKind.CheckBox)
        {
            var marca = new Switch
            {
                IsToggled = EstaMarcada(campo.Value),
                ThumbColor = Colors.White,
                OnColor = Color.FromArgb("#2F81F7"),
                HorizontalOptions = LayoutOptions.Start,
            };

            caja.Add(marca);
            _campos.Add((campo.Name, campo.Value, () => marca.IsToggled ? "Yes" : "Off"));
            return caja;
        }

        var entrada = new Entry
        {
            Text = campo.Value,
            TextColor = Colors.White,
            PlaceholderColor = Color.FromArgb("#6E7781"),
            Placeholder = "Escribe el valor",
        };

        caja.Add(entrada);
        _campos.Add((campo.Name, campo.Value, () => entrada.Text ?? string.Empty));
        return caja;
    }

    private static bool EstaMarcada(string valor)
        => valor.Trim().ToLowerInvariant() is "yes" or "on" or "1" or "si" or "sí" or "true" or "x";

    private async Task AceptarAsync()
    {
        var valores = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (nombre, original, leer) in _campos)
        {
            var nuevo = leer();
            if (!string.Equals(nuevo, original, StringComparison.Ordinal))
            {
                valores[nombre] = nuevo;
            }
        }

        await CerrarAsync(valores.Count == 0 ? null : valores);
    }

    private async Task CerrarAsync(IReadOnlyDictionary<string, string>? valores)
    {
        if (_cerrando)
        {
            return;
        }

        _cerrando = true;
        try
        {
            if (Navigation.ModalStack.Count > 0)
            {
                await Navigation.PopModalAsync();
            }
        }
        finally
        {
            _resultado.TrySetResult(valores);
        }
    }
}
