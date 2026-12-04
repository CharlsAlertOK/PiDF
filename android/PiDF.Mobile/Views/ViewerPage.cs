using System.Globalization;
using PiDF.Core.Imaging;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Visor sencillo: dibuja las páginas del PDF una debajo de otra con PDFium, en el
/// propio móvil y sin conexión.
/// </summary>
public sealed class ViewerPage : ContentPage
{
    private const int MaximoPaginas = 40;
    private const int AnchoMaximo = 1600;

    private readonly string _nombre;
    private readonly byte[] _contenido;
    private readonly VerticalStackLayout _paginas = new() { Spacing = 10 };
    private readonly Label _estado = new() { TextColor = Color.FromArgb("#A7B0BC") };

    public ViewerPage(string nombre, byte[] contenido)
    {
        _nombre = nombre;
        _contenido = contenido;

        Title = nombre;
        BackgroundColor = Color.FromArgb("#10141A");

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 12,
                Spacing = 12,
                Children = { _estado, _paginas },
            },
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            await RenderAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir «{_nombre}»: {exception.Message}";
        }
    }

    private async Task RenderAsync()
    {
        _estado.Text = "Abriendo…";
        await Task.Yield();

        using var documento = PdfiumDocument.Load(_contenido);

        var info = DeviceDisplay.MainDisplayInfo;
        var ancho = (int)Math.Min(AnchoMaximo, info.Width / Math.Max(1, info.Density));
        ancho = Math.Max(320, ancho - 24);

        var total = documento.PageCount;
        var hasta = Math.Min(total, MaximoPaginas);

        for (var i = 0; i < hasta; i++)
        {
            _estado.Text = string.Create(CultureInfo.CurrentCulture, $"Página {i + 1} de {total}…");

            using var pagina = documento.LoadPage(i);
            var alto = (int)Math.Max(1, pagina.Height * (ancho / pagina.Width));

            var buffer = new byte[ancho * alto * 4];
            pagina.RenderPage(buffer, ancho, alto, ancho * 4);

            using var memoria = new MemoryStream(buffer.Length / 2);
            PngWriter.WriteFromBgra(memoria, buffer, ancho, alto, ancho * 4);
            var png = memoria.ToArray();

            _paginas.Add(new Image
            {
                Source = ImageSource.FromStream(() => new MemoryStream(png)),
                Aspect = Aspect.Fill,
                HorizontalOptions = LayoutOptions.Fill,
                HeightRequest = alto,
            });

            // Deja respirar a la interfaz entre página y página.
            await Task.Yield();
        }

        _estado.Text = total > MaximoPaginas
            ? string.Create(CultureInfo.CurrentCulture, $"{_nombre} · {total} páginas (se muestran las {MaximoPaginas} primeras)")
            : string.Create(CultureInfo.CurrentCulture, $"{_nombre} · {total} página(s)");
    }
}
