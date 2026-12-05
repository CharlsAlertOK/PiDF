using System.Globalization;
using PiDF.Annotations;
using PiDF.Core.Imaging;
using PiDF.Pdf;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>
/// Visor con herramientas: dibuja las páginas del PDF una debajo de otra con PDFium,
/// en el propio móvil y sin conexión, y permite girar, extraer, borrar y unir.
/// </summary>
public sealed class ViewerPage : ContentPage
{
    private const int MaximoPaginas = 40;
    private const int AnchoMaximo = 1600;

    private string _nombre;
    private byte[] _contenido;
    private int _paginaActual;
    private int _totalPaginas;

    private readonly VerticalStackLayout _paginas = new() { Spacing = 10 };
    private readonly List<Image> _imagenes = [];
    private ScrollView? _lienzo;
    private string? _clave;
    private AnnotationKind? _pendiente;
    private readonly List<(int Pagina, AnnotationRect Rect, string Color)> _pintadas = [];
    private readonly Label _estado = new() { TextColor = Color.FromArgb("#A7B0BC") };
    private readonly Label _posicion = new() { TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center };

    public ViewerPage(string nombre, byte[] contenido)
    {
        _nombre = nombre;
        _contenido = contenido;

        Title = nombre;
        BackgroundColor = Color.FromArgb("#10141A");

        _lienzo = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 12,
                Spacing = 12,
                Children = { BuildPager(), _estado, _paginas },
            },
        };

        var raiz = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
            },
        };

        raiz.Add(_lienzo, 0, 0);
        raiz.Add(BuildBottomBar(), 0, 1);

        Content = raiz;
    }

    /// <summary>Barra inferior con las acciones de cada día y un menú para el resto.</summary>
    private Grid BuildBottomBar()
    {
        var barra = new Grid
        {
            Padding = new Thickness(4, 6),
            ColumnSpacing = 2,
            BackgroundColor = Color.FromArgb("#161B22"),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
            },
        };

        barra.Add(ActionButton("⟳", "Girar", (_, _) => Apply("Girando…", () => PdfPageOperations.Rotate(_contenido, _paginaActual, 1))), 0, 0);
        barra.Add(ActionButton("⧉", "Extraer", async (_, _) => await ExtractAsync()), 1, 0);
        barra.Add(ActionButton("🔍", "Buscar", async (_, _) => await SearchAsync()), 2, 0);
        barra.Add(ActionButton("↗", "Enviar", async (_, _) => await ShareAsync(_contenido, _nombre)), 3, 0);
        barra.Add(ActionButton("⋯", "Más", async (_, _) => await ShowMoreAsync()), 4, 0);

        return barra;
    }

    private static VerticalStackLayout ActionButton(string icono, string texto, EventHandler clicked)
    {
        var contenido = new VerticalStackLayout
        {
            Spacing = 0,
            Padding = new Thickness(0, 6),
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                new Label
                {
                    Text = icono,
                    FontSize = 20,
                    TextColor = Colors.White,
                    HorizontalTextAlignment = TextAlignment.Center,
                },
                new Label
                {
                    Text = texto,
                    FontSize = 10,
                    TextColor = Color.FromArgb("#A7B0BC"),
                    HorizontalTextAlignment = TextAlignment.Center,
                },
            },
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += (sender, args) => clicked(sender, EventArgs.Empty);
        contenido.GestureRecognizers.Add(toque);

        return contenido;
    }

    /// <summary>Menú con las acciones que no caben en la barra.</summary>
    private async Task ShowMoreAsync()
    {
        var opcion = await DisplayActionSheetAsync(
            "Más acciones",
            "Cancelar",
            null,
            "Dividir en páginas",
            "Borrar esta página",
            "Unir con otro PDF",
            "Guardar como PNG",
            "Guardar texto",
            "Compartir el PDF",
            "Anotar",
            "Firmar");

        switch (opcion)
        {
            case "Dividir en páginas":
                await SplitAsync();
                break;
            case "Borrar esta página":
                await DeleteAsync();
                break;
            case "Unir con otro PDF":
                await MergeAsync();
                break;
            case "Guardar como PNG":
                await SharePagePngAsync();
                break;
            case "Guardar texto":
                await SharePageTextAsync();
                break;
            case "Compartir el PDF":
                await ShareAsync(_contenido, _nombre);
                break;
            case "Anotar":
                await ChooseAnnotationAsync();
                break;
            case "Firmar":
                await StampSignatureAsync();
                break;
        }
    }

    /// <summary>Busca texto en todo el documento y salta a la primera coincidencia.</summary>
    private async Task SearchAsync()
    {
        var consulta = await DisplayPromptAsync("Buscar", "Texto a buscar", "Buscar", "Cancelar", "por ejemplo: devolución");
        if (string.IsNullOrWhiteSpace(consulta))
        {
            return;
        }

        try
        {
            _estado.Text = $"Buscando «{consulta}»…";
            await Task.Yield();

            IReadOnlyList<PdfSearchHit> coincidencias;
            using (var documento = PdfiumDocument.Load(_contenido))
            {
                coincidencias = documento.Search(consulta);
            }

            if (coincidencias.Count == 0)
            {
                _estado.Text = string.Create(CultureInfo.CurrentCulture, $"Sin resultados para «{consulta}».");
                return;
            }

            var paginas = coincidencias.Select(hit => hit.PageIndex).Distinct().OrderBy(i => i).ToList();
            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"{coincidencias.Count} coincidencia(s) de «{consulta}» en {paginas.Count} página(s).");

            await JumpToPageAsync(paginas[0]);
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo buscar: {exception.Message}";
        }
    }

    /// <summary>Desplaza la vista hasta la página indicada.</summary>
    private async Task JumpToPageAsync(int pageIndex)
    {
        if (_lienzo is null || pageIndex < 0 || pageIndex >= _imagenes.Count)
        {
            return;
        }

        _paginaActual = pageIndex;
        UpdatePosition();
        await _lienzo.ScrollToAsync(_imagenes[pageIndex], ScrollToPosition.Start, true);
    }

    private HorizontalStackLayout BuildPager()
    {
        var anterior = new Button { Text = "‹", WidthRequest = 44, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
        var siguiente = new Button { Text = "›", WidthRequest = 44, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };

        anterior.Clicked += (_, _) => GoTo(_paginaActual - 1);
        siguiente.Clicked += (_, _) => GoTo(_paginaActual + 1);

        var fila = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
        fila.Add(anterior);
        fila.Add(_posicion);
        fila.Add(siguiente);

        return fila;
    }

    /// <summary>Elige la página sobre la que actúan las herramientas.</summary>
    private void GoTo(int index)
    {
        if (_totalPaginas == 0)
        {
            return;
        }

        _paginaActual = Math.Clamp(index, 0, _totalPaginas - 1);
        UpdatePosition();
    }

    private void UpdatePosition()
        => _posicion.Text = string.Create(
            CultureInfo.CurrentCulture,
            $"Página {_paginaActual + 1} de {Math.Max(1, _totalPaginas)}");

    /// <summary>Aplica una operación al documento y vuelve a dibujarlo.</summary>
    private void Apply(string mensaje, Func<byte[]> operacion)
    {
        try
        {
            _estado.Text = mensaje;
            _contenido = operacion();
            _ = RenderAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo hacer el cambio: {exception.Message}";
        }
    }

    private async Task ExtractAsync()
    {
        try
        {
            var parte = PdfPageOperations.Extract(_contenido, [_paginaActual]);
            var nombre = $"{Path.GetFileNameWithoutExtension(_nombre)}-pagina{_paginaActual + 1}.pdf";
            await ShareAsync(parte, nombre);
            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"Página {_paginaActual + 1} lista para guardar o enviar.");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo extraer: {exception.Message}";
        }
    }

    /// <summary>Parte el documento en un PDF por página y los comparte para guardarlos.</summary>
    private async Task SplitAsync()
    {
        if (_totalPaginas < 2)
        {
            _estado.Text = "El documento ya tiene una sola página.";
            return;
        }

        try
        {
            _estado.Text = "Dividiendo…";
            await Task.Yield();

            var carpeta = Path.Combine(FileSystem.CacheDirectory, "partes");
            Directory.CreateDirectory(carpeta);

            var baseNombre = Path.GetFileNameWithoutExtension(_nombre);
            var archivos = new List<ShareFile>(_totalPaginas);

            for (var i = 0; i < _totalPaginas; i++)
            {
                var parte = PdfPageOperations.Extract(_contenido, [i]);
                var ruta = Path.Combine(carpeta, $"{baseNombre}-pagina{i + 1:00}.pdf");
                await File.WriteAllBytesAsync(ruta, parte);
                archivos.Add(new ShareFile(ruta));
            }

            await Share.Default.RequestAsync(new ShareMultipleFilesRequest
            {
                Title = baseNombre,
                Files = archivos,
            });

            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"{archivos.Count} archivos listos para guardar o enviar.");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo dividir: {exception.Message}";
        }
    }

    private async Task DeleteAsync()
    {        if (_totalPaginas <= 1)
        {
            _estado.Text = "Un documento no puede quedarse sin páginas.";
            return;
        }

        var confirmar = await DisplayAlertAsync(
            "Borrar página",
            $"¿Quitar la página {_paginaActual + 1} de {_totalPaginas}?",
            "Borrar",
            "Cancelar");

        if (confirmar)
        {
            Apply("Borrando…", () => PdfPageOperations.Delete(_contenido, [_paginaActual]));
        }
    }

    private async Task MergeAsync()
    {
        try
        {
            var elegido = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Elige el PDF que quieres añadir",
            });

            if (elegido is null)
            {
                return;
            }

            using var origen = await elegido.OpenReadAsync();
            using var memoria = new MemoryStream();
            await origen.CopyToAsync(memoria);

            _contenido = DocumentTools.Merge([_contenido, memoria.ToArray()]);
            _nombre = $"{Path.GetFileNameWithoutExtension(_nombre)}+{Path.GetFileNameWithoutExtension(elegido.FileName)}.pdf";
            Title = _nombre;
            await RenderAsync();
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo unir: {exception.Message}";
        }
    }

    /// <summary>Pinta encima del PNG las anotaciones añadidas en esta sesión.</summary>
    private void PaintAnnotations(byte[] buffer, int ancho, int alto, double paginaAncho, double paginaAlto, int pagina)
    {
        foreach (var (paginaAnotada, rect, color) in _pintadas)
        {
            if (paginaAnotada != pagina)
            {
                continue;
            }

            var (r, g, b) = Hex(color);

            var x0 = (int)Math.Clamp(rect.Left / paginaAncho * ancho, 0, ancho - 1);
            var x1 = (int)Math.Clamp(rect.Right / paginaAncho * ancho, 0, ancho - 1);
            var y0 = (int)Math.Clamp((1 - (rect.Top / paginaAlto)) * alto, 0, alto - 1);
            var y1 = (int)Math.Clamp((1 - (rect.Bottom / paginaAlto)) * alto, 0, alto - 1);

            for (var y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++)
            {
                for (var x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++)
                {
                    var i = ((y * ancho) + x) * 4;
                    if (i < 0 || i + 3 >= buffer.Length)
                    {
                        continue;
                    }

                    buffer[i] = (byte)((buffer[i] * 60 + (b * 195)) / 255);
                    buffer[i + 1] = (byte)((buffer[i + 1] * 60 + (g * 195)) / 255);
                    buffer[i + 2] = (byte)((buffer[i + 2] * 60 + (r * 195)) / 255);
                }
            }
        }
    }

    private static (int R, int G, int B) Hex(string color)
    {
        if (color.Length == 7 && color[0] == '#')
        {
            return (
                Convert.ToInt32(color.Substring(1, 2), 16),
                Convert.ToInt32(color.Substring(3, 2), 16),
                Convert.ToInt32(color.Substring(5, 2), 16));
        }

        return (255, 212, 0);
    }

    /// <summary>Coloca la anotación elegida donde se ha tocado la página.</summary>
    private async Task PlaceAnnotationAsync(int pageIndex, Point? posicion, int anchoPintado, int altoPintado)
    {
        var tipo = _pendiente;
        if (tipo is null || posicion is null || anchoPintado <= 0 || altoPintado <= 0)
        {
            return;
        }

        try
        {
            _estado.Text = "Anotando…";
            await Task.Yield();

            byte[] actualizado;
            AnnotationRect rectGuardado = default;
            string colorGuardado = "#FFD400";

            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(pageIndex);

                var x = posicion.Value.X / anchoPintado * pagina.Width;
                var y = (1 - (posicion.Value.Y / altoPintado)) * pagina.Height;

                var ancho = tipo.Value is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut
                    ? Math.Min(160, pagina.Width * 0.45)
                    : Math.Min(180, pagina.Width * 0.35);

                var alto = tipo.Value is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut
                    ? Math.Max(10, ancho * 0.14)
                    : Math.Max(40, ancho * 0.35);

                var izquierda = Math.Clamp(x - (ancho / 2), 0, Math.Max(0, pagina.Width - ancho));
                var abajo = Math.Clamp(y - (alto / 2), 0, Math.Max(0, pagina.Height - alto));

                var anotacion = new Annotation
                {
                    Page = pageIndex,
                    Kind = tipo.Value,
                    Rect = new AnnotationRect(izquierda, abajo, izquierda + ancho, abajo + alto),
                    Color = ColorForKind(tipo.Value),
                    Contents = tipo.Value == AnnotationKind.Note ? "Nota" : null,
                };

                rectGuardado = anotacion.Rect;
                colorGuardado = anotacion.Color;

                var anotacionEscrita = AnnotationBridge.Apply(documento, [anotacion]);
                if (anotacionEscrita == 0)
                {
                    throw new InvalidOperationException("el motor no aceptó la anotación (página fuera de rango o tipo no soportado).");
                }
                actualizado = documento.SaveBytes();
            }

            _contenido = actualizado;
            _pendiente = null;
            _pintadas.Add((pageIndex, rectGuardado, colorGuardado));

            await RenderAsync();
            _estado.Text = $"Anotación añadida en la página {pageIndex + 1}. Usa «Más → Compartir el PDF» para guardarla.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo anotar: {exception.Message}";
        }
    }

    /// <summary>Estampa una firma visible con el usuario y la fecha en el centro de la página.</summary>
    private async Task StampSignatureAsync()
    {
        try
        {
            _estado.Text = "Firmando…";
            await Task.Yield();

            var paginaActual = _paginaActual;
            var texto = $"Firmado por {Environment.UserName} el {DateTime.Now:d}";

            byte[] actualizado;
            AnnotationRect rectGuardado;
            const string colorFirma = "#1565C0";

            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(paginaActual);

                var ancho = Math.Min(pagina.Width * 0.7, 260);
                var alto = Math.Max(20, ancho * 0.18);
                var izquierda = (pagina.Width - ancho) / 2;
                var abajo = (pagina.Height - alto) / 2;

                var anotacion = new Annotation
                {
                    Page = paginaActual,
                    Kind = AnnotationKind.FreeText,
                    Rect = new AnnotationRect(izquierda, abajo, izquierda + ancho, abajo + alto),
                    Color = colorFirma,
                    Contents = texto,
                };

                rectGuardado = anotacion.Rect;

                if (AnnotationBridge.Apply(documento, [anotacion]) == 0)
                {
                    throw new InvalidOperationException("el motor no aceptó la firma.");
                }

                actualizado = documento.SaveBytes();
            }

            _contenido = actualizado;
            _pintadas.Add((paginaActual, rectGuardado, colorFirma));
            await RenderAsync();
            _estado.Text = $"Firmado en la página {paginaActual + 1}: «{texto}».";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo firmar: {exception.Message}";
        }
    }

    private static string ColorForKind(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Highlight => "#FFD400",
        AnnotationKind.Underline => "#1976D2",
        AnnotationKind.StrikeOut => "#E53935",
        AnnotationKind.Note => "#FFB300",
        _ => "#C2185B",
    };

    /// <summary>Pregunta qué anotación colocar y espera al siguiente toque.</summary>
    private async Task ChooseAnnotationAsync()
    {
        var opcion = await DisplayActionSheetAsync(
            "¿Qué quieres añadir? Después toca la página.",
            "Cancelar",
            null,
            "Resaltar",
            "Recuadro",
            "Flecha",
            "Lápiz",
            "Nota");

        _pendiente = opcion switch
        {
            "Resaltar" => AnnotationKind.Highlight,
            "Recuadro" => AnnotationKind.Square,
            "Flecha" => AnnotationKind.Arrow,
            "Lápiz" => AnnotationKind.Ink,
            "Nota" => AnnotationKind.Note,
            _ => null,
        };

        _estado.Text = _pendiente is null
            ? _estado.Text
            : $"Toca la página para poner «{opcion}».";
    }

    /// <summary>Comparte la página actual como imagen PNG a 150 ppp.</summary>
    private async Task SharePagePngAsync()
    {
        try
        {
            _estado.Text = "Preparando la imagen…";
            await Task.Yield();

            const int dpi = 150;

            using var documento = PdfiumDocument.Load(_contenido, _clave);
            using var pagina = documento.LoadPage(_paginaActual);

            var ancho = Math.Max(1, (int)Math.Round(pagina.Width * dpi / 72.0));
            var alto = Math.Max(1, (int)Math.Round(pagina.Height * dpi / 72.0));

            var buffer = new byte[ancho * alto * 4];
            pagina.RenderPage(buffer, ancho, alto, ancho * 4);

            using var memoria = new MemoryStream();
            PngWriter.WriteFromBgra(memoria, buffer, ancho, alto, ancho * 4);

            var nombre = $"{Path.GetFileNameWithoutExtension(_nombre)}-pagina{_paginaActual + 1:000}.png";
            var destino = Path.Combine(FileSystem.CacheDirectory, nombre);
            await File.WriteAllBytesAsync(destino, memoria.ToArray());

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = nombre,
                File = new ShareFile(destino),
            });

            _estado.Text = $"Página {_paginaActual + 1} lista como imagen ({ancho}×{alto} px).";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo crear la imagen: {exception.Message}";
        }
    }

    /// <summary>Comparte el texto de la página actual como archivo .txt.</summary>
    private async Task SharePageTextAsync()
    {
        try
        {
            _estado.Text = "Extrayendo el texto…";
            await Task.Yield();

            string texto;
            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                texto = documento.GetTextLayout(_paginaActual).Text;
            }

            if (string.IsNullOrWhiteSpace(texto))
            {
                _estado.Text = $"La página {_paginaActual + 1} no tiene texto (puede ser un escaneo).";
                return;
            }

            var nombre = $"{Path.GetFileNameWithoutExtension(_nombre)}-pagina{_paginaActual + 1:000}.txt";
            var destino = Path.Combine(FileSystem.CacheDirectory, nombre);
            await File.WriteAllTextAsync(destino, texto);

            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = nombre,
                File = new ShareFile(destino),
            });

            _estado.Text = $"Texto de la página {_paginaActual + 1} listo para compartir.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo extraer el texto: {exception.Message}";
        }
    }

    private static async Task ShareAsync(byte[] contenido, string nombre)
    {
        var destino = Path.Combine(FileSystem.CacheDirectory, nombre);
        await File.WriteAllBytesAsync(destino, contenido);

        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = nombre,
            File = new ShareFile(destino),
        });
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        try
        {
            await RenderAsync();
        }
        catch (PdfiumException) when (_clave is null)
        {
            var clave = await DisplayPromptAsync(
                "Documento protegido",
                "Escribe la contraseña del PDF",
                "Abrir",
                "Cancelar",
                "contraseña");

            if (string.IsNullOrEmpty(clave))
            {
                _estado.Text = "Hace falta la contraseña para abrir este documento.";
                return;
            }

            _clave = clave;
            try
            {
                await RenderAsync();
            }
            catch (Exception exception)
            {
                _estado.Text = $"No se pudo abrir «{_nombre}»: {exception.Message}";
            }
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir «{_nombre}»: {exception.Message}";
        }
    }

    private async Task RenderAsync()
    {
        _paginas.Clear();
        _imagenes.Clear();
        _estado.Text = "Abriendo…";
        await Task.Yield();

        using var documento = PdfiumDocument.Load(_contenido, _clave);

        var info = DeviceDisplay.MainDisplayInfo;
        var ancho = (int)Math.Min(AnchoMaximo, info.Width / Math.Max(1, info.Density));
        ancho = Math.Max(320, ancho - 24);

        _totalPaginas = documento.PageCount;
        _paginaActual = Math.Clamp(_paginaActual, 0, Math.Max(0, _totalPaginas - 1));
        UpdatePosition();

        var hasta = Math.Min(_totalPaginas, MaximoPaginas);

        for (var i = 0; i < hasta; i++)
        {
            _estado.Text = string.Create(CultureInfo.CurrentCulture, $"Página {i + 1} de {_totalPaginas}…");

            using var pagina = documento.LoadPage(i);
            var alto = (int)Math.Max(1, pagina.Height * (ancho / pagina.Width));

            var buffer = new byte[ancho * alto * 4];
            pagina.RenderPage(buffer, ancho, alto, ancho * 4);

            // PDFium escribe la anotación pero no genera su apariencia, así que el
            // visor la pinta aquí para que el usuario vea lo que acaba de añadir.
            PaintAnnotations(buffer, ancho, alto, pagina.Width, pagina.Height, i);

            using var memoria = new MemoryStream(buffer.Length / 2);
            PngWriter.WriteFromBgra(memoria, buffer, ancho, alto, ancho * 4);
            var png = memoria.ToArray();

            var imagen = new Image
            {
                Source = ImageSource.FromStream(() => new MemoryStream(png)),
                Aspect = Aspect.Fill,
                HorizontalOptions = LayoutOptions.Fill,
                HeightRequest = alto,
            };

            var indicePagina = i;
            var anchoPintado = ancho;
            var altoPintado = alto;
            var toque = new TapGestureRecognizer();
            toque.Tapped += async (_, args) => await PlaceAnnotationAsync(indicePagina, args.GetPosition(imagen), anchoPintado, altoPintado);
            imagen.GestureRecognizers.Add(toque);

            _paginas.Add(imagen);
            _imagenes.Add(imagen);

            // Deja respirar a la interfaz entre página y página.
            await Task.Yield();
        }

        _estado.Text = _totalPaginas > MaximoPaginas
            ? string.Create(CultureInfo.CurrentCulture, $"{_nombre} · {_totalPaginas} páginas (se muestran las {MaximoPaginas} primeras)")
            : string.Create(CultureInfo.CurrentCulture, $"{_nombre} · {_totalPaginas} página(s)");
    }
}
