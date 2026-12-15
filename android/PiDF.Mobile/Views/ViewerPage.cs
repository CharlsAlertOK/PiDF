using System.Globalization;
using System.Text.Json;
using PiDF.Annotations;
using PiDF.Cloud;
using PiDF.Core.Imaging;
using PiDF.Labels;
using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.PdfWrite;

namespace PiDF.Mobile.Views;

/// <summary>
/// Visor con herramientas: dibuja las páginas del PDF una debajo de otra con PDFium,
/// en el propio móvil y sin conexión, y permite girar, extraer, borrar y unir.
/// </summary>
public sealed class ViewerPage : ContentPage
{
    private const int MaximoPaginas = 40;

    /// <summary>Ancho máximo de render en píxeles físicos (no DIPs): evita gastar memoria
    /// de más en pantallas enormes sin perder nitidez en las normales.</summary>
    private const int AnchoMaximo = 2000;

    private const double ZoomMinimo = 1.0;
    private const double ZoomMaximo = 4.0;
    private const string ClaveFirma = "pidf.firma";
    private const string ClaveFirmas = "pidf.firmas";

    private string _nombre;
    private byte[] _contenido;
    private int _paginaActual;
    private int _totalPaginas;

    private readonly VerticalStackLayout _paginas = new() { Spacing = 10 };
    private readonly List<Image> _imagenes = [];
    private ScrollView? _lienzo;
    private string? _clave;
    private AnnotationKind? _pendiente;
    private IReadOnlyList<IReadOnlyList<PointF>>? _firmaPendiente;
    private string? _modoEdicion;
    private string _textoPendiente = string.Empty;
    private double _tamanoPendiente = 12;
    private Point? _esquinaRecorte;
    private int _paginaRecorte;
    private readonly List<Pintada> _pintadas = [];
    private readonly Label _estado = new() { TextColor = Color.FromArgb("#A7B0BC") };
    private readonly Label _posicion = new() { TextColor = Colors.White, VerticalTextAlignment = TextAlignment.Center, FontSize = 13 };
    private readonly Grid _barraSuperior;
    private readonly Grid _barraInferior;
    private readonly Label _iconoMenu = new()
    {
        Text = "⋮",
        FontSize = 20,
        TextColor = Colors.White,
        HorizontalTextAlignment = TextAlignment.Center,
        VerticalTextAlignment = TextAlignment.Center,
    };

    private bool _barraVisible;
    private bool _modoEditor;

    /// <summary>Icono y nombre de la herramienta activa, a la izquierda de la barra de abajo.</summary>
    private readonly Label _indicadorIcono = new()
    {
        FontSize = 17,
        TextColor = Color.FromArgb("#6C7784"),
        VerticalTextAlignment = TextAlignment.Center,
        IsVisible = false,
    };

    /// <summary>Puntero normal: lo que hace el dedo cuando no hay herramienta.</summary>
    private readonly Microsoft.Maui.Controls.Shapes.Path _indicadorPuntero = new()
    {
        Data = (Microsoft.Maui.Controls.Shapes.Geometry)new Microsoft.Maui.Controls.Shapes.PathGeometryConverter()
            .ConvertFromInvariantString("M4 2v16l4-4 3 6 3-1.5-3-6h5z"),
        Fill = Colors.White,
        Aspect = Stretch.Uniform,
        WidthRequest = 18,
        HeightRequest = 18,
        VerticalOptions = LayoutOptions.Center,
    };

    private readonly Label _indicadorNombre = new()
    {
        Text = "Sin herramienta",
        FontSize = 11,
        TextColor = Color.FromArgb("#6C7784"),
        VerticalTextAlignment = TextAlignment.Center,
    };

    private readonly List<Point> _arrastrePuntos = [];
    private readonly SemaphoreSlim _render = new(1, 1);
    private bool _cargado;

    // Zoom de todo el documento (pellizco o doble toque). Las páginas se redimensionan
    // para que el ScrollView siga midiendo bien el contenido al ampliar.
    private double _zoom = 1.0;
    private readonly List<(double Ancho, double Alto)> _tamanosBase = [];

    /// <summary>Ancho en píxeles con el que se dibujaron las páginas (para redibujar una sola).</summary>
    private int _anchoPxRender;
    private DateTime _ultimoToque = DateTime.MinValue;
    private Point _ultimoToquePunto;
    private int _toqueMarca;
    private CancellationTokenSource? _zoomAviso;

    /// <summary>Aviso breve del nivel de zoom, sobre el documento.</summary>
    private readonly Label _zoomIndicador = new()
    {
        TextColor = Colors.White,
        BackgroundColor = Color.FromArgb("#D91B2128"),
        FontSize = 13,
        Padding = new Thickness(14, 5),
        Margin = new Thickness(0, 56, 0, 0),
        HorizontalOptions = LayoutOptions.Center,
        VerticalOptions = LayoutOptions.Start,
        InputTransparent = true,
        IsVisible = false,
    };

    public ViewerPage(string nombre, byte[] contenido)
    {
        _nombre = nombre;
        _contenido = contenido;

        Title = nombre;
        BackgroundColor = Color.FromArgb("#0D1117");

        // El visor va a pantalla completa: la barra de MAUI estorba y la propia
        // barra se oculta hasta que se toca la página.
        NavigationPage.SetHasNavigationBar(this, false);

        _lienzo = new ScrollView
        {
            Orientation = ScrollOrientation.Both,
            Content = new VerticalStackLayout
            {
                Padding = 12,
                Spacing = 12,
                Children = { _paginas },
            },
        };

        _barraSuperior = BuildTopBar();
        _barraSuperior.IsVisible = false;

        _barraInferior = BuildEditBar();
        _barraInferior.IsVisible = false;

        var raiz = new Grid
        {
            // Cada barra ocupa su propia fila: al ocultarse no dejan hueco y al
            // mostrarse empujan el documento en vez de taparlo.
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
            },
        };

        raiz.Add(_barraSuperior, 0, 0);
        raiz.Add(_lienzo, 0, 1);
        raiz.Add(_zoomIndicador, 0, 1);
        raiz.Add(_barraInferior, 0, 2);

        Content = raiz;
    }

    /// <summary>Barra de arriba: atrás, nombre del documento y el menú de los tres puntos.</summary>
    private Grid BuildTopBar()
    {
        var barra = new Grid
        {
            Padding = new Thickness(4, 6, 4, 8),
            ColumnSpacing = 2,
            RowSpacing = 4,
            BackgroundColor = Color.FromArgb("#F2161B22"),
            VerticalOptions = LayoutOptions.Start,
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Auto),
            },
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };

        barra.Add(TopButton(NuevoIcono("←"), () => Navigation.PopAsync()), 0, 0);
        barra.Add(
            new Label
            {
                Text = _nombre,
                TextColor = Colors.White,
                FontSize = 14,
                LineBreakMode = LineBreakMode.TailTruncation,
                VerticalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(8, 0),
            },
            1,
            0);
        barra.Add(TopButton(_iconoMenu, AlPulsarMenuAsync), 2, 0);

        var paginador = BuildPager();
        paginador.HorizontalOptions = LayoutOptions.Center;
        barra.Add(paginador, 0, 1);
        Grid.SetColumnSpan(paginador, 3);

        _estado.FontSize = 11;
        _estado.HorizontalTextAlignment = TextAlignment.Center;
        _estado.Margin = new Thickness(8, 2, 8, 0);
        barra.Add(_estado, 0, 2);
        Grid.SetColumnSpan(_estado, 3);

        return barra;
    }

    private static Label NuevoIcono(string icono) => new()
    {
        Text = icono,
        FontSize = 20,
        TextColor = Colors.White,
        HorizontalTextAlignment = TextAlignment.Center,
        VerticalTextAlignment = TextAlignment.Center,
    };

    private static Border TopButton(Label contenido, Func<Task> accion)
    {
        var boton = new Border
        {
            BackgroundColor = Colors.Transparent,
            StrokeThickness = 0,
            Padding = new Thickness(12, 8),
            Content = contenido,
        };

        var toque = new TapGestureRecognizer();
        toque.Tapped += async (_, _) => await accion();
        boton.GestureRecognizers.Add(toque);

        return boton;
    }

    /// <summary>Barra de abajo del modo edición: herramienta activa a la izquierda y las acciones a la derecha.</summary>
    private Grid BuildEditBar()
    {
        var barra = new Grid
        {
            Padding = new Thickness(12, 6),
            ColumnSpacing = 2,
            BackgroundColor = Color.FromArgb("#161B22"),
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            },
        };

        barra.Add(new HorizontalStackLayout
        {
            Spacing = 6,
            VerticalOptions = LayoutOptions.Center,
            Children = { _indicadorPuntero, _indicadorIcono, _indicadorNombre },
        }, 0, 0);
        barra.Add(ActionButton("✎", "Anotar", async (_, _) => await ChooseAnnotationAsync()), 1, 0);
        barra.Add(ActionButton("T", "Texto", async (_, _) => await PrepareTextAsync()), 2, 0);
        barra.Add(ActionButton("✍", "Firmar", async (_, _) => await FirmarAsync()), 3, 0);
        barra.Add(ActionButton("⊞", "Herramientas", async (_, _) => await AbrirEdicionAsync()), 4, 0);

        return barra;
    }

    /// <summary>Escribe en la barra de abajo el icono y el nombre de la herramienta activa.</summary>
    private void ActualizarIndicador()
    {
        var (icono, nombre) = _modoEdicion switch
        {
            "texto" => ("T", "Texto"),
            "tapar" => ("▮", "Tapar"),
            "recortar" => ("⌗", "Recortar"),
            "redactar" => ("█", "Redactar"),
            "firma" => ("✍", "Firma"),
            _ => _pendiente switch
            {
                AnnotationKind.Highlight => ("🖍", "Resaltar"),
                AnnotationKind.Underline => ("_", "Subrayar"),
                AnnotationKind.StrikeOut => ("S", "Tachar"),
                AnnotationKind.Square => ("▭", "Recuadro"),
                AnnotationKind.Arrow => ("→", "Flecha"),
                AnnotationKind.Ink => ("✎", "Lápiz"),
                AnnotationKind.Note => ("📝", "Nota"),
                _ => (string.Empty, "Sin herramienta"),
            },
        };

        var activa = _modoEdicion is not null || _pendiente is not null;

        _indicadorIcono.Text = icono;
        _indicadorIcono.IsVisible = activa;
        _indicadorPuntero.IsVisible = !activa;
        _indicadorNombre.Text = nombre;

        var color = activa ? Color.FromArgb("#4CD137") : Color.FromArgb("#A7B0BC");
        _indicadorIcono.TextColor = color;
        _indicadorNombre.TextColor = color;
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

    /// <summary>El botón de arriba a la derecha: abre el menú o cierra el modo edición.</summary>
    private async Task AlPulsarMenuAsync()
    {
        if (_modoEditor)
        {
            SalirDeEdicion();
            return;
        }

        await AbrirMenuAsync();
    }

    /// <summary>Modo edición: sale la barra de abajo con las herramientas.</summary>
    private void ActivarEdicion()
    {
        _modoEditor = true;
        _barraVisible = true;
        _barraSuperior.IsVisible = true;
        _barraInferior.IsVisible = true;
        _iconoMenu.Text = "Listo";
        _iconoMenu.FontSize = 13;
        _iconoMenu.FontAttributes = FontAttributes.Bold;
        ActualizarIndicador();
        _estado.Text = "Modo edición: elige una herramienta abajo.";
    }

    private void SalirDeEdicion()
    {
        _modoEditor = false;
        _barraInferior.IsVisible = false;
        _modoEdicion = null;
        _pendiente = null;
        _firmaPendiente = null;
        _iconoMenu.Text = "⋮";
        _iconoMenu.FontSize = 20;
        _iconoMenu.FontAttributes = FontAttributes.None;
        ActualizarIndicador();
        _estado.Text = string.Empty;
    }

    /// <summary>Panel con todas las herramientas de edición.</summary>
    private async Task AbrirEdicionAsync()
    {
        var opcion = await PanelHerramientas.MostrarAsync(this, "Editar", Menus.Edicion);

        if (opcion is not null)
        {
            await EjecutarAccionAsync(opcion);
        }
    }

    /// <summary>Muestra u oculta la barra: el visor se ve limpio y el toque la saca.</summary>
    private void AlternarBarra()
    {
        _barraVisible = !_barraVisible;
        _barraSuperior.IsVisible = _barraVisible;

        if (_modoEditor)
        {
            _barraInferior.IsVisible = _barraVisible;
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        PantallaCompleta(false);
    }

    /// <summary>Esconde las barras del sistema para leer el PDF a pantalla completa.</summary>
    private static void PantallaCompleta(bool activa)
    {
#if ANDROID
        var ventana = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window;
        if (ventana is null)
        {
            return;
        }

        var control = AndroidX.Core.View.WindowCompat.GetInsetsController(ventana, ventana.DecorView);
        if (control is null)
        {
            return;
        }

        if (activa)
        {
            control.Hide(AndroidX.Core.View.WindowInsetsCompat.Type.SystemBars());
            control.SystemBarsBehavior = AndroidX.Core.View.WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
        }
        else
        {
            control.Show(AndroidX.Core.View.WindowInsetsCompat.Type.SystemBars());
        }
#endif
    }

    /// <summary>Menú de los tres puntos: lo básico del visor y la puerta a la edición.</summary>
    private async Task AbrirMenuAsync()
    {
        var opcion = await PanelHerramientas.MostrarAsync(this, "Documento", Menus.Visor);

        if (opcion == "Editar el documento")
        {
            ActivarEdicion();
            return;
        }

        if (opcion is not null)
        {
            await EjecutarAccionAsync(opcion);
        }
    }

    /// <summary>Ejecuta la herramienta elegida en el panel.</summary>
    private async Task EjecutarAccionAsync(string opcion)
    {
        switch (opcion)
        {
            case "Imprimir en este dispositivo":
                await ImprimirEnDispositivoAsync();
                break;
            case "Imprimir en el PC":
                await ImprimirAsync();
                break;
            case "Escanear las etiquetas 4×6":
                await ExtraerEtiquetasAsync();
                break;
            case "Dividir en páginas":
                await SplitAsync();
                break;
            case "Añadir una página en blanco":
                AddBlankPage();
                break;
            case "Borrar esta página":
                await DeleteAsync();
                break;
            case "Mover esta página":
                await MovePageAsync();
                break;
            case "Unir con otro PDF":
                await MergeAsync();
                break;
            case "Insertar otro PDF":
                await InsertAsync();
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
            case "Buscar":
                await SearchAsync();
                break;
            case "Girar":
                await GirarAsync();
                break;
            case "Extraer":
                await ExtractAsync();
                break;
            case "Anotar":
                await ChooseAnnotationAsync();
                break;
            case "Escribir texto":
                await PrepareTextAsync();
                break;
            case "Tapar una zona":
                PrepareCover();
                break;
            case "Redactar una zona":
                PrepareRedaction();
                break;
            case "Recortar zona":
                PrepareCrop();
                break;
            case "Documento y seguridad":
                await DocumentoSeguridadAsync();
                break;
            case "Firmar":
            case "Firmar dibujando":
            case "Mi firma guardada":
                await FirmarAsync();
                break;
        }
    }

    /// <summary>
    /// Busca las etiquetas 4×6 del documento y deja un PDF nuevo con una página por
    /// etiqueta, recortada y derecha. El resto de las páginas se descarta.
    /// </summary>
    private async Task ExtraerEtiquetasAsync()
    {
        try
        {
            _estado.Text = "Buscando etiquetas 4×6…";
            await Task.Yield();

            var etiquetas = await Task.Run(() =>
            {
                using var documento = PdfiumDocument.Load(_contenido, _clave);

                return LabelDetector
                    .Order(LabelDetector.DetectDocument(
                        documento,
                        new LabelDetectionOptions { LabelSize = LabelSize.FourBySix },
                        cancellationToken: CancellationToken.None))
                    .ToList();
            });

            if (etiquetas.Count == 0)
            {
                _estado.Text = string.Empty;
                await DisplayAlertAsync(
                    "Sin etiquetas",
                    "No se han encontrado etiquetas 4×6 en este documento.",
                    "Vale");
                return;
            }

            var seguir = await DisplayAlertAsync(
                "Etiquetas encontradas",
                etiquetas.Count == 1
                    ? "Hay 1 etiqueta 4×6. Se creará un PDF con esa única página recortada y se quitarán las demás."
                    : $"Hay {etiquetas.Count} etiquetas 4×6. Se creará un PDF con esas {etiquetas.Count} páginas recortadas y se quitarán las demás.",
                "Extraer",
                "Cancelar");

            if (!seguir)
            {
                _estado.Text = string.Empty;
                return;
            }

            _estado.Text = "Recortando las etiquetas…";

            var soloEtiquetas = await Task.Run(() => LabelExtractor.CreateDocument(
                _contenido,
                etiquetas,
                new LabelExportOptions
                {
                    LabelSize = LabelSize.FourBySix,
                    RotateToFitLabel = true,
                    Password = _clave,
                }));

            var nombre = $"{Path.GetFileNameWithoutExtension(_nombre)}-etiquetas.pdf";

            // Primero los recientes y después el visor: así el motor no se usa
            // en dos hilos a la vez (el visor renderiza al aparecer).
            await Recientes.GuardarAsync(nombre, soloEtiquetas);
            await Navigation.PushAsync(new ViewerPage(nombre, soloEtiquetas));

            _estado.Text = etiquetas.Count == 1
                ? "1 etiqueta extraída. Puedes imprimirla desde el menú: «Imprimir en este dispositivo» o «Imprimir en el PC»."
                : string.Create(CultureInfo.CurrentCulture, $"{etiquetas.Count} etiquetas extraídas. Puedes imprimirlas desde el menú: «Imprimir en este dispositivo» o «Imprimir en el PC».");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudieron extraer las etiquetas: {exception.Message}";
        }
    }

    /// <summary>
    /// Abre el diálogo de impresión de Android con este documento: sirve para las
    /// impresoras del propio teléfono (Wi-Fi, USB/OTG, apps del fabricante) y para
    /// «Guardar como PDF». No necesita cuenta ni el PC encendido.
    /// </summary>
    private async Task ImprimirEnDispositivoAsync()
    {
#if ANDROID
        try
        {
            _estado.Text = "Preparando la impresión…";

            var aImprimir = _contenido;
            if (_clave is not null)
            {
                // Los servicios de impresión no saben abrir un PDF con contraseña:
                // se les manda una copia sin cifrar, solo en memoria.
                var clave = _clave;
                aImprimir = await Task.Run(() => PdfProtector.RemoveProtection(_contenido, clave));
            }

            if (!ImpresoraSistema.Imprimir(_nombre, aImprimir))
            {
                _estado.Text = string.Empty;
                await DisplayAlertAsync(
                    "Sin impresión del sistema",
                    "Este teléfono no tiene ningún servicio de impresión disponible. Instala el servicio de impresión de tu impresora o usa «Imprimir en el PC».",
                    "Entendido");
                return;
            }

            _estado.Text = "Elige la impresora en el diálogo de Android.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo imprimir: {exception.Message}";
        }
#else
        await DisplayAlertAsync(
            "Solo en Android",
            "La impresión del sistema solo está disponible en Android. En este dispositivo usa «Imprimir en el PC».",
            "Vale");
#endif
    }

    /// <summary>
    /// Manda este documento a una impresora de la cuenta: las de tu PC o las que te
    /// comparta otra cuenta. Si la impresora es de etiquetas, recorta antes las 4×6.
    /// </summary>
    public async Task ImprimirAsync()
    {
        var cliente = await Nube.ConSesionAsync();
        if (cliente is null)
        {
            var abrir = await DisplayAlertAsync(
                "Necesitas una cuenta",
                "Para imprimir en el PC hay que tener la cuenta abierta. ¿La abrimos?",
                "Abrir la cuenta",
                "Ahora no");

            if (abrir)
            {
                await Navigation.PushAsync(new AccountPage());
            }

            return;
        }

        try
        {
            _estado.Text = "Buscando impresoras en tu cuenta…";
            var disponibles = await Nube.ImpresorasAsync(cliente, CancellationToken.None);

            if (disponibles.Count == 0)
            {
                _estado.Text = string.Empty;
                await DisplayAlertAsync(
                    "Sin impresoras en la cuenta",
                    "Tu cuenta no tiene impresoras disponibles: enciende el PC con πDF y comparte una, o pide que te la compartan desde otra cuenta. También puedes imprimir en las impresoras del propio móvil con «Imprimir en este dispositivo».",
                    "Entendido");
                return;
            }

            var nombres = disponibles.Select(disponible => disponible.Impresora.Name).ToArray();
            var elegida = await DisplayActionSheetAsync("¿En qué impresora?", "Cancelar", null, nombres);

            if (string.IsNullOrWhiteSpace(elegida))
            {
                _estado.Text = string.Empty;
                return;
            }

            var indice = Array.IndexOf(nombres, elegida);
            if (indice < 0)
            {
                _estado.Text = string.Empty;
                return;
            }

            var disponible = disponibles[indice];
            var impresora = disponible.Impresora;
            var esEtiqueta = impresora.IsLabelPrinter;

            _estado.Text = "Preparando el envío…";

            var aEnviar = new List<(string Nombre, byte[] Contenido)>();
            if (esEtiqueta)
            {
                // La detección de etiquetas es pesada: fuera del hilo de la interfaz.
                var clave = _clave;
                aEnviar.AddRange(await Task.Run(() => Nube.RecortarEtiquetas(_nombre, _contenido, clave)));
            }

            if (aEnviar.Count == 0)
            {
                aEnviar.Add((_nombre, _contenido));
            }

            foreach (var (nombre, contenido) in aEnviar)
            {
                await disponible.Servicio.SendAsync(
                    nombre,
                    contenido,
                    new SendToPrinterOptions
                    {
                        IsLabel = esEtiqueta,
                        PaperSize = esEtiqueta ? impresora.LabelSize ?? "4x6" : null,
                        PrinterName = impresora.Name,
                        PrinterId = impresora.Id,
                    },
                    CancellationToken.None);
            }

            _estado.Text = aEnviar.Count > 1
                ? $"Enviadas {aEnviar.Count} etiquetas 4×6 a «{impresora.Name}»."
                : $"Enviado a «{impresora.Name}». Se imprime en cuanto el PC pueda.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo imprimir: {exception.Message}";
        }
        finally
        {
            cliente.Dispose();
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
            using (var documento = PdfiumDocument.Load(_contenido, _clave))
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
        var anterior = new Button { Text = "‹", WidthRequest = 40, HeightRequest = 32, FontSize = 16, Padding = 0, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };
        var siguiente = new Button { Text = "›", WidthRequest = 40, HeightRequest = 32, FontSize = 16, Padding = 0, BackgroundColor = Color.FromArgb("#1B2128"), TextColor = Colors.White };

        anterior.Clicked += (_, _) => GoTo(_paginaActual - 1);
        siguiente.Clicked += (_, _) => GoTo(_paginaActual + 1);

        var fila = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
        fila.Add(anterior);
        fila.Add(_posicion);
        fila.Add(siguiente);

        return fila;
    }

    /// <summary>Salta a una página: actualiza el número y desplaza el documento.</summary>
    private void GoTo(int index)
    {
        if (_totalPaginas == 0)
        {
            return;
        }

        _paginaActual = Math.Clamp(index, 0, _totalPaginas - 1);
        UpdatePosition();

        if (_lienzo is not null && _paginaActual < _imagenes.Count)
        {
            _ = _lienzo.ScrollToAsync(_imagenes[_paginaActual], ScrollToPosition.Start, true);
        }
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
            var parte = PdfPageOperations.Extract(_contenido, [_paginaActual], _clave);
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

    /// <summary>Gira la página actual un cuarto de vuelta en el sentido de las agujas del reloj.</summary>
    private async Task GirarAsync()
    {
        try
        {
            _estado.Text = "Girando…";
            await Task.Yield();

            _contenido = PdfPageOperations.Rotate(_contenido, _paginaActual, 1, _clave);
            _pintadas.Clear();

            await RenderAsync();
            _estado.Text = $"Página {_paginaActual + 1} girada 90°. Comparte el PDF para guardar el cambio.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo girar: {exception.Message}";
        }
    }

    /// <summary>
    /// Parte el documento en un PDF por página, o por los tramos que diga el usuario, y los
    /// comparte para guardarlos.
    /// </summary>
    private async Task SplitAsync()
    {
        if (_totalPaginas < 2)
        {
            _estado.Text = "El documento ya tiene una sola página.";
            return;
        }

        var modo = await DisplayActionSheetAsync(
            "Dividir",
            "Cancelar",
            null,
            "Una página por archivo",
            "Por tramos (1-5, 8, 10-12)");

        if (string.IsNullOrWhiteSpace(modo) || modo == "Cancelar")
        {
            return;
        }

        var tramos = new List<(int First, int Last)>();

        if (modo == "Por tramos (1-5, 8, 10-12)")
        {
            var mitad = Math.Max(1, _totalPaginas / 2);
            var texto = await DisplayPromptAsync(
                "Tramos",
                $"Escribe los tramos del 1 al {_totalPaginas}. Ejemplo: 1-5, 8, 10-12",
                "Dividir",
                "Cancelar",
                string.Create(CultureInfo.CurrentCulture, $"1-{mitad}, {mitad + 1}-{_totalPaginas}"));

            if (string.IsNullOrWhiteSpace(texto))
            {
                return;
            }

            if (!TryParseRanges(texto, _totalPaginas, tramos))
            {
                _estado.Text = "No entendí los tramos. Se escribe así: 1-5, 8, 10-12.";
                return;
            }
        }
        else
        {
            for (var i = 0; i < _totalPaginas; i++)
            {
                tramos.Add((i, i));
            }
        }

        try
        {
            _estado.Text = "Dividiendo…";
            await Task.Yield();

            var carpeta = Path.Combine(FileSystem.CacheDirectory, "partes");
            Directory.CreateDirectory(carpeta);

            var baseNombre = Path.GetFileNameWithoutExtension(_nombre);
            var archivos = new List<ShareFile>(tramos.Count);

            foreach (var (primero, ultimo) in tramos)
            {
                var indices = new List<int>();
                for (var i = primero; i <= ultimo; i++)
                {
                    indices.Add(i);
                }

                var parte = PdfPageOperations.Extract(_contenido, indices, _clave);
                var sufijo = primero == ultimo
                    ? string.Create(CultureInfo.CurrentCulture, $"pagina{primero + 1:00}")
                    : string.Create(CultureInfo.CurrentCulture, $"{primero + 1:00}-{ultimo + 1:00}");

                var ruta = Path.Combine(carpeta, $"{baseNombre}-{sufijo}.pdf");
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

    /// <summary>Lee textos como «1-5, 8, 10-12». Devuelve los tramos con base 0.</summary>
    private static bool TryParseRanges(string texto, int total, List<(int First, int Last)> tramos)
    {
        foreach (var trozo in texto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partes = trozo.Split('-', StringSplitOptions.TrimEntries);

            if (partes.Length is 0 or > 2
                || !int.TryParse(partes[0], NumberStyles.Integer, CultureInfo.CurrentCulture, out var primera))
            {
                return false;
            }

            var ultima = primera;
            if (partes.Length == 2
                && !int.TryParse(partes[1], NumberStyles.Integer, CultureInfo.CurrentCulture, out ultima))
            {
                return false;
            }

            if (primera < 1 || ultima < primera || ultima > total)
            {
                return false;
            }

            tramos.Add((primera - 1, ultima - 1));
        }

        return tramos.Count > 0;
    }

    private async Task DeleteAsync()
    {
        if (_totalPaginas <= 1)        {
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
            _pintadas.Clear();
            Apply("Borrando…", () => PdfPageOperations.Delete(_contenido, [_paginaActual], _clave));
        }
    }

    /// <summary>Añade una página en blanco al final, del mismo tamaño que la última.</summary>
    private void AddBlankPage()
    {
        double ancho = PdfPageOperations.LetterWidth;
        double alto = PdfPageOperations.LetterHeight;

        try
        {
            using var documento = PdfiumDocument.Load(_contenido, _clave);
            if (documento.PageCount > 0)
            {
                (ancho, alto) = documento.GetPageSize(documento.PageCount - 1);
            }
        }
        catch (PdfiumException)
        {
            // Si no se puede leer el tamaño de la última página se usa carta.
        }

        Apply(
            "Añadiendo una página en blanco…",
            () => PdfPageOperations.AppendBlankPage(_contenido, ancho, alto, _clave));
    }

    /// <summary>Cambia de sitio la página que se está viendo.</summary>
    private async Task MovePageAsync()
    {
        if (_totalPaginas < 2)
        {
            _estado.Text = "El documento tiene una sola página: no hay nada que mover.";
            return;
        }

        var respuesta = await DisplayPromptAsync(
            "Mover página",
            $"¿A qué posición llevo la página {_paginaActual + 1}? (de 1 a {_totalPaginas})",
            "Mover",
            "Cancelar",
            (_paginaActual + 1).ToString(CultureInfo.CurrentCulture),
            keyboard: Keyboard.Numeric);

        if (!int.TryParse(respuesta, NumberStyles.Integer, CultureInfo.CurrentCulture, out var posicion)
            || posicion < 1
            || posicion > _totalPaginas)
        {
            return;
        }

        try
        {
            _estado.Text = "Moviendo…";
            await Task.Yield();

            _contenido = PdfPageOperations.Move(_contenido, _paginaActual, posicion - 1, _clave);
            _paginaActual = posicion - 1;
            _pintadas.Clear();

            await RenderAsync();
            _estado.Text = $"La página se ha movido a la posición {posicion}.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo mover: {exception.Message}";
        }
    }

    /// <summary>Inserta otro PDF justo después de la página que se está viendo.</summary>
    private async Task InsertAsync()
    {
        try
        {
            var elegido = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Elige el PDF que quieres insertar",
                FileTypes = FilePickerFileType.Pdf,
            });

            if (elegido is null)
            {
                return;
            }

            using var origen = await elegido.OpenReadAsync();
            using var memoria = new MemoryStream();
            await origen.CopyToAsync(memoria);

            _estado.Text = "Insertando…";
            await Task.Yield();

            _contenido = PdfPageOperations.Insert(
                _contenido,
                memoria.ToArray(),
                Math.Min(_paginaActual + 1, _totalPaginas),
                _clave);

            _pintadas.Clear();
            await RenderAsync();
            _estado.Text = $"«{elegido.FileName}» insertado tras la página {_paginaActual + 1}.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo insertar: {exception.Message}";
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

            _contenido = DocumentTools.Merge([_contenido, memoria.ToArray()], _clave);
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
    private static void PintarAnotaciones(
        byte[] buffer,
        int ancho,
        int alto,
        double paginaAncho,
        double paginaAlto,
        int pagina,
        IReadOnlyList<Pintada> pintadas)
    {
        foreach (var pintada in pintadas)
        {
            if (pintada.Pagina != pagina)
            {
                continue;
            }

            var (r, g, b) = Hex(pintada.Color);

            // La firma dibujada se repasa trazo a trazo: un rectángulo relleno taparía el documento.
            if (pintada.Puntos is { Count: > 1 } puntos)
            {
                var escalaX = ancho / paginaAncho;
                var escalaY = alto / paginaAlto;

                for (var i = 1; i < puntos.Count; i++)
                {
                    var x0 = (int)(puntos[i - 1].X * escalaX);
                    var y0 = (int)(alto - (puntos[i - 1].Y * escalaY));
                    var x1 = (int)(puntos[i].X * escalaX);
                    var y1 = (int)(alto - (puntos[i].Y * escalaY));

                    DibujarLinea(buffer, ancho, alto, x0, y0, x1, y1, r, g, b);
                }

                continue;
            }

            var rect = pintada.Rect;

            var izquierda = (int)Math.Clamp(rect.Left / paginaAncho * ancho, 0, ancho - 1);
            var derecha = (int)Math.Clamp(rect.Right / paginaAncho * ancho, 0, ancho - 1);
            var arriba = (int)Math.Clamp((1 - (rect.Top / paginaAlto)) * alto, 0, alto - 1);
            var abajo = (int)Math.Clamp((1 - (rect.Bottom / paginaAlto)) * alto, 0, alto - 1);

            for (var y = Math.Min(arriba, abajo); y <= Math.Max(arriba, abajo); y++)
            {
                for (var x = Math.Min(izquierda, derecha); x <= Math.Max(izquierda, derecha); x++)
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

    /// <summary>Traza una línea de 3 píxeles de grosor (Bresenham) sobre el PNG.</summary>
    private static void DibujarLinea(byte[] buffer, int ancho, int alto, int x0, int y0, int x1, int y1, int r, int g, int b)
    {
        var dx = Math.Abs(x1 - x0);
        var dy = Math.Abs(y1 - y0);
        var sx = x0 < x1 ? 1 : -1;
        var sy = y0 < y1 ? 1 : -1;
        var error = dx - dy;

        while (true)
        {
            for (var grosorY = -1; grosorY <= 1; grosorY++)
            {
                for (var grosorX = -1; grosorX <= 1; grosorX++)
                {
                    var x = x0 + grosorX;
                    var y = y0 + grosorY;

                    if (x < 0 || y < 0 || x >= ancho || y >= alto)
                    {
                        continue;
                    }

                    var i = ((y * ancho) + x) * 4;
                    if (i < 0 || i + 3 >= buffer.Length)
                    {
                        continue;
                    }

                    buffer[i] = (byte)((buffer[i] * 40 + (b * 215)) / 255);
                    buffer[i + 1] = (byte)((buffer[i + 1] * 40 + (g * 215)) / 255);
                    buffer[i + 2] = (byte)((buffer[i + 2] * 40 + (r * 215)) / 255);
                }
            }

            if (x0 == x1 && y0 == y1)
            {
                break;
            }

            var doble = error * 2;
            if (doble > -dy)
            {
                error -= dy;
                x0 += sx;
            }

            if (doble < dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }

    /// <summary>Marca de una anotación añadida en esta sesión, para pintarla sobre la vista previa.</summary>
    private readonly record struct Pintada(
        int Pagina,
        AnnotationRect Rect,
        string Color,
        IReadOnlyList<AnnotationPoint>? Puntos);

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

    private bool HayHerramientaActiva => _modoEdicion is not null || _pendiente is not null;

    /// <summary>Herramientas que se colocan con un toque, no arrastrando.</summary>
    private bool HerramientaDeToque
        => _modoEdicion is "texto" or "firma" || _pendiente == AnnotationKind.Note;

    /// <summary>Aplica el zoom actual a todas las páginas (ancho y alto en DIPs).</summary>
    private void AplicarZoom()
    {
        for (var i = 0; i < _imagenes.Count && i < _tamanosBase.Count; i++)
        {
            _imagenes[i].WidthRequest = _tamanosBase[i].Ancho * _zoom;
            _imagenes[i].HeightRequest = _tamanosBase[i].Alto * _zoom;
        }
    }

    /// <summary>Muestra un aviso breve con el nivel de zoom, que se apaga solo.</summary>
    private void MostrarZoom()
    {
        _zoomIndicador.Text = $"Zoom {(int)Math.Round(_zoom * 100)} %";
        _zoomIndicador.IsVisible = true;

        _zoomAviso?.Cancel();
        _zoomAviso = new CancellationTokenSource();
        _ = OcultarZoomAsync(_zoomAviso.Token);
    }

    private async Task OcultarZoomAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(1100, token);
            _zoomIndicador.IsVisible = false;
        }
        catch (TaskCanceledException)
        {
            // Otro cambio de zoom ha renovado el aviso.
        }
    }

    /// <summary>Cambia el nivel de zoom y conserva la posición de lectura en proporción.</summary>
    private async Task CambiarZoomAsync(double nuevoZoom)
    {
        nuevoZoom = Math.Clamp(nuevoZoom, ZoomMinimo, ZoomMaximo);
        if (Math.Abs(nuevoZoom - _zoom) < 0.01)
        {
            return;
        }

        var anterior = _zoom;
        var ratio = nuevoZoom / anterior;

        _zoom = nuevoZoom;
        AplicarZoom();
        MostrarZoom();

        // Lo que se estaba viendo sigue en la misma proporción de la pantalla.
        if (_lienzo is not null)
        {
            await _lienzo.ScrollToAsync(_lienzo.ScrollX * ratio, _lienzo.ScrollY * ratio, false);
        }
    }

    /// <summary>
    /// Toque y arrastre sobre la página. Se engancha al evento nativo porque MAUI no
    /// da la posición del dedo al arrastrar. Con herramienta se queda el gesto, para
    /// que la página no se mueva y se pueda marcar; sin herramienta se deja pasar,
    /// así que el dedo desplaza el documento y un toque corto abre la barra o la nota.
    /// </summary>
    private void EngancharArrastre(Image imagen, int pageIndex, int anchoPintado, int altoPintado)
    {
#if ANDROID
        Android.Views.View? vista = null;
        var inicio = default(Point);

        // Android da las coordenadas del toque en píxeles físicos, pero las imágenes
        // se miden en DIPs: se convierten aquí para que las cuentas cuadren en
        // cualquier densidad de pantalla. Con zoom, además se normalizan al tamaño
        // base de la página, para que las herramientas sigan apuntando al mismo sitio.
        var densidad = Math.Max(0.1, DeviceDisplay.MainDisplayInfo.Density);
        var pellizcoBase = 0.0;
        var zoomInicial = 1.0;

        double DistanciaEntreDedos(Android.Views.MotionEvent evento)
        {
            var dx = evento.GetX(1) - evento.GetX(0);
            var dy = evento.GetY(1) - evento.GetY(0);
            return Math.Sqrt((dx * dx) + (dy * dy));
        }

        void AlTocar(object? sender, Android.Views.View.TouchEventArgs args)
        {
            var evento = args.Event;
            if (evento is null)
            {
                return;
            }

            var x = evento.GetX() / densidad / _zoom;
            var y = evento.GetY() / densidad / _zoom;

            switch (evento.ActionMasked)
            {
                case Android.Views.MotionEventActions.Down:
                    // Pellizco directo (dos dedos ya apoyados): arranca el zoom.
                    if (!HayHerramientaActiva && evento.PointerCount >= 2)
                    {
                        pellizcoBase = DistanciaEntreDedos(evento);
                        zoomInicial = _zoom;
                        vista?.Parent?.RequestDisallowInterceptTouchEvent(true);
                        args.Handled = true;
                        break;
                    }

                    inicio = new Point(x, y);
                    _arrastrePuntos.Clear();
                    _arrastrePuntos.Add(inicio);

                    if (HayHerramientaActiva)
                    {
                        // Con herramienta nadie intercepta: la página no se mueve.
                        vista?.Parent?.RequestDisallowInterceptTouchEvent(true);
                    }

                    // Se consume siempre para recibir también el Up; si no hay
                    // herramienta, el ScrollView intercepta en cuanto se desplaza.
                    args.Handled = true;
                    break;

                case Android.Views.MotionEventActions.PointerDown:
                    // Al apoyar el segundo dedo (sin herramienta) arranca el pellizco.
                    if (!HayHerramientaActiva && evento.PointerCount >= 2)
                    {
                        pellizcoBase = DistanciaEntreDedos(evento);
                        zoomInicial = _zoom;
                        vista?.Parent?.RequestDisallowInterceptTouchEvent(true);
                        args.Handled = true;
                    }

                    break;

                case Android.Views.MotionEventActions.Move:
                    // Pellizco en curso: el zoom sigue a la distancia entre los dedos.
                    if (!HayHerramientaActiva && pellizcoBase > 0 && evento.PointerCount >= 2)
                    {
                        var factor = DistanciaEntreDedos(evento) / pellizcoBase;
                        var nuevoZoom = Math.Clamp(zoomInicial * factor, ZoomMinimo, ZoomMaximo);

                        // Con saltos de al menos un 2 % se redimensionan menos veces
                        // las páginas durante el pellizco; al soltar se ajusta fino.
                        if (Math.Abs(nuevoZoom - _zoom) > 0.02)
                        {
                            _zoom = nuevoZoom;
                            AplicarZoom();
                            MostrarZoom();
                        }

                        args.Handled = true;
                        break;
                    }

                    if (HayHerramientaActiva)
                    {
                        _arrastrePuntos.Add(new Point(x, y));
                    }

                    args.Handled = true;
                    break;

                case Android.Views.MotionEventActions.Up:
                    var fin = new Point(x, y);
                    var puntos = _arrastrePuntos.ToList();
                    _arrastrePuntos.Clear();
                    args.Handled = true;

                    // Al levantar el último dedo termina el pellizco y el ScrollView
                    // vuelve a poder desplazar. Se aplica el zoom definitivo.
                    if (pellizcoBase > 0 && evento.PointerCount <= 1)
                    {
                        pellizcoBase = 0;
                        vista?.Parent?.RequestDisallowInterceptTouchEvent(false);
                        AplicarZoom();
                    }

                    var corto = Math.Abs(x - inicio.X) < 18 && Math.Abs(y - inicio.Y) < 18;

                    // Sin herramienta: doble toque cambia el zoom y el toque simple
                    // (confirmado tras un instante) saca la barra o abre la nota.
                    if (!HayHerramientaActiva)
                    {
                        if (!corto)
                        {
                            break;
                        }

                        var ahora = DateTime.UtcNow;
                        var esDobleToque = (ahora - _ultimoToque) < TimeSpan.FromMilliseconds(300)
                            && Math.Abs(x - _ultimoToquePunto.X) < 40
                            && Math.Abs(y - _ultimoToquePunto.Y) < 40;

                        _ultimoToque = ahora;
                        _ultimoToquePunto = fin;

                        if (esDobleToque)
                        {
                            _ultimoToque = DateTime.MinValue;
                            _toqueMarca++;
                            MainThread.BeginInvokeOnMainThread(async () =>
                                await CambiarZoomAsync(Math.Abs(_zoom - 1.0) < 0.05 ? 2.5 : 1.0));
                            break;
                        }

                        // El toque simple se confirma solo si no llega un segundo toque.
                        var marca = ++_toqueMarca;
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(320);
                                if (Volatile.Read(ref _toqueMarca) == marca)
                                {
                                    MainThread.BeginInvokeOnMainThread(async () =>
                                        await OnToqueAsync(pageIndex, fin, anchoPintado, altoPintado));
                                }
                            }
                            catch (Exception)
                            {
                                // Un toque que ya no se puede atender no debe romper nada.
                            }
                        });
                        break;
                    }

                    // Con herramienta: toque corto para las de un punto, arrastre para el resto.
                    if (corto && HerramientaDeToque)
                    {
                        MainThread.BeginInvokeOnMainThread(async () =>
                            await OnToqueAsync(pageIndex, fin, anchoPintado, altoPintado));
                        break;
                    }

                    MainThread.BeginInvokeOnMainThread(async () =>
                        await OnArrastreAsync(pageIndex, inicio, fin, puntos, anchoPintado, altoPintado));
                    break;

                case Android.Views.MotionEventActions.PointerUp:
                    // Queda un solo dedo: se acaba el pellizco y el ScrollView puede
                    // volver a desplazar con él. Se aplica el zoom definitivo.
                    if (pellizcoBase > 0 && evento.PointerCount <= 1)
                    {
                        pellizcoBase = 0;
                        vista?.Parent?.RequestDisallowInterceptTouchEvent(false);
                        AplicarZoom();
                    }

                    args.Handled = true;
                    break;

                case Android.Views.MotionEventActions.Cancel:
                    pellizcoBase = 0;
                    vista?.Parent?.RequestDisallowInterceptTouchEvent(false);
                    _arrastrePuntos.Clear();
                    args.Handled = true;
                    break;
            }
        }

        imagen.HandlerChanged += (_, _) =>
        {
            if (vista is not null)
            {
                vista.Touch -= AlTocar;
            }

            vista = imagen.Handler?.PlatformView as Android.Views.View;
            if (vista is not null)
            {
                vista.Touch += AlTocar;
            }
        };
#endif
    }

    /// <summary>Zona arrastrada, en fracciones de la página (0 a 1, con el cero abajo).</summary>
    private static (float Izquierda, float Abajo, float Derecha, float Arriba) ZonaArrastrada(
        Point inicio,
        Point fin,
        int anchoPintado,
        int altoPintado)
    {
        var x1 = (float)(inicio.X / anchoPintado);
        var x2 = (float)(fin.X / anchoPintado);
        var y1 = (float)(1 - (inicio.Y / altoPintado));
        var y2 = (float)(1 - (fin.Y / altoPintado));

        return (
            Math.Clamp(Math.Min(x1, x2), 0f, 1f),
            Math.Clamp(Math.Min(y1, y2), 0f, 1f),
            Math.Clamp(Math.Max(x1, x2), 0f, 1f),
            Math.Clamp(Math.Max(y1, y2), 0f, 1f));
    }

    /// <summary>Aplica la herramienta activa a la zona que se acaba de arrastrar.</summary>
    private async Task OnArrastreAsync(
        int pageIndex,
        Point inicio,
        Point fin,
        IReadOnlyList<Point> puntos,
        int anchoPintado,
        int altoPintado)
    {
        if (!HayHerramientaActiva || anchoPintado <= 0 || altoPintado <= 0)
        {
            return;
        }

        // Un roce sin recorrido se trata como un toque: se da un tamaño mínimo.
        var esToque = Math.Abs(fin.X - inicio.X) < 10 && Math.Abs(fin.Y - inicio.Y) < 10;
        if (esToque)
        {
            var ancho = Math.Max(60, anchoPintado * 0.35);
            fin = new Point(inicio.X + ancho, inicio.Y + (ancho * 0.35));
        }

        var zona = ZonaArrastrada(inicio, fin, anchoPintado, altoPintado);

        if (zona.Derecha - zona.Izquierda <= 0.005f || zona.Arriba - zona.Abajo <= 0.005f)
        {
            return;
        }

        switch (_modoEdicion)
        {
            case "tapar":
                await PlaceCoverAsync(pageIndex, null, anchoPintado, altoPintado, zona);
                return;
            case "recortar":
                await PlaceCropAsync(pageIndex, null, anchoPintado, altoPintado, zona);
                return;
            case "redactar":
                await PlaceRedactionAsync(pageIndex, null, anchoPintado, altoPintado, zona);
                return;
            case "texto":
                // El texto se coloca con un toque, no arrastrando.
                return;
            case "firma":
                // La firma también se coloca con un toque.
                return;
        }

        if (_pendiente is { } tipo && tipo != AnnotationKind.Note)
        {
            if (tipo == AnnotationKind.Ink)
            {
                // El lápiz sigue los puntos del dedo; un toque sin recorrido se
                // convierte en un trazo mínimo con las dos esquinas del gesto.
                var trazo = puntos.Count > 1 ? puntos : new List<Point> { inicio, fin };
                await PlaceInkAsync(pageIndex, trazo, anchoPintado, altoPintado);
                return;
            }

            // Resaltar, subrayar y tachar siguen las líneas del texto, como en
            // Word: el arrastre marca el texto que hay entre los dos puntos.
            if (tipo is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut
                && await MarcarTextoAsync(pageIndex, inicio, fin, esToque, anchoPintado, altoPintado))
            {
                return;
            }

            await PlaceAnnotationAsync(pageIndex, null, anchoPintado, altoPintado, zona);
        }
    }

    /// <summary>Dibuja los trazos del lápiz como una anotación de tinta real en la página.</summary>
    private async Task PlaceInkAsync(
        int pageIndex,
        IReadOnlyList<Point> puntos,
        int anchoPintado,
        int altoPintado)
    {
        if (puntos.Count < 2 || anchoPintado <= 0 || altoPintado <= 0)
        {
            return;
        }

        try
        {
            _estado.Text = "Dibujando…";
            await Task.Yield();

            const string color = "#C2185B";
            var contenido = _contenido;
            var clave = _clave;

            // El trazo viaja en coordenadas de la vista (DIPs, cero arriba):
            // InkGeometry se encarga de pasarlas al PDF (cero abajo). El motor PDF
            // trabaja en segundo plano para que la interfaz siga respondiendo.
            var trazo = puntos.Select(punto => new InkPoint(punto.X, punto.Y)).ToList();

            var (actualizado, anotaciones) = await Task.Run(() =>
            {
                using var documento = PdfiumDocument.Load(contenido, clave);
                using var pagina = documento.LoadPage(pageIndex);

                var trazos = new List<IReadOnlyList<InkPoint>> { trazo };

                var minX = double.MaxValue;
                var maxX = double.MinValue;
                var minY = double.MaxValue;
                var maxY = double.MinValue;

                foreach (var punto in puntos)
                {
                    var x = punto.X / anchoPintado * pagina.Width;
                    var y = (1 - (punto.Y / altoPintado)) * pagina.Height;
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }

                var margen = 2.0;
                var izquierda = Math.Clamp(minX - margen, 0, Math.Max(0, pagina.Width - margen));
                var abajo = Math.Clamp(minY - margen, 0, Math.Max(0, pagina.Height - margen));
                var derecha = Math.Min(pagina.Width, Math.Max(maxX + margen, izquierda + 2));
                var arriba = Math.Min(pagina.Height, Math.Max(maxY + margen, abajo + 2));

                var nuevas = InkGeometry.Build(
                    pageIndex,
                    trazos,
                    izquierda,
                    abajo,
                    derecha - izquierda,
                    arriba - abajo,
                    color);

                if (AnnotationBridge.Apply(documento, nuevas) == 0)
                {
                    throw new InvalidOperationException("el motor no aceptó el trazo.");
                }

                return (documento.SaveBytes(), nuevas);
            });

            _contenido = actualizado;
            foreach (var anotacion in anotaciones)
            {
                _pintadas.Add(new Pintada(pageIndex, anotacion.Rect, anotacion.Color, anotacion.Points));
            }

            // Solo se redibuja la página del trazo: antes se reconstruía el
            // documento entero (varias páginas) y se notaba como un parpadeo.
            await RenderPaginaAsync(pageIndex);
            _estado.Text = $"Trazo dibujado en la página {pageIndex + 1}. Puedes seguir dibujando.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo dibujar: {exception.Message}";
        }
    }

    /// <summary>Abre la nota que haya más cerca del punto tocado. Devuelve si encontró alguna.</summary>
    private async Task<bool> MostrarNotaAsync(int pageIndex, Point posicion, int anchoPintado, int altoPintado)
    {
        if (anchoPintado <= 0 || altoPintado <= 0)
        {
            return false;
        }

        var x = (float)(posicion.X / anchoPintado);
        var y = (float)(1 - (posicion.Y / altoPintado));

        try
        {
            using var documento = PdfiumDocument.Load(_contenido, _clave);
            var nota = AnnotationBridge
                .Read(documento)
                .Where(anotacion => anotacion.Page == pageIndex && anotacion.Kind == AnnotationKind.Note)
                .Where(anotacion => Math.Abs(anotacion.Rect.Left - x) < 0.08f && Math.Abs(anotacion.Rect.Bottom - y) < 0.08f)
                .FirstOrDefault();

            if (nota is null)
            {
                return false;
            }

            await DisplayAlertAsync("Nota", string.IsNullOrWhiteSpace(nota.Contents) ? "(sin texto)" : nota.Contents, "Cerrar");
            return true;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo leer la nota: {exception.Message}";
            return false;
        }
    }

    /// <summary>Coloca la anotación elegida donde se ha tocado la página.</summary>
    /// <summary>Un toque sobre la página: abre su nota, alterna la barra o coloca la herramienta.</summary>
    private async Task OnToqueAsync(int pageIndex, Point posicion, int anchoPintado, int altoPintado)
    {
        // Sin herramienta el documento está en modo lectura: el toque abre la nota
        // que haya debajo y, si no hay ninguna, muestra u oculta la barra.
        if (_modoEdicion is null && _pendiente is null)
        {
            if (!await MostrarNotaAsync(pageIndex, posicion, anchoPintado, altoPintado))
            {
                AlternarBarra();
            }

            return;
        }

        switch (_modoEdicion)
        {
            case "texto":
                await PlaceTextAsync(pageIndex, posicion, anchoPintado, altoPintado);
                return;
            case "tapar":
                await PlaceCoverAsync(pageIndex, posicion, anchoPintado, altoPintado);
                return;
            case "recortar":
                await PlaceCropAsync(pageIndex, posicion, anchoPintado, altoPintado);
                return;
            case "redactar":
                await PlaceRedactionAsync(pageIndex, posicion, anchoPintado, altoPintado);
                return;
            case "firma":
                if (_firmaPendiente is { } trazos)
                {
                    await StampStrokesAsync(trazos, pageIndex, posicion, anchoPintado, altoPintado);
                }

                return;
            default:
                await PlaceAnnotationAsync(pageIndex, posicion, anchoPintado, altoPintado);
                return;
        }
    }

    /// <summary>Pide el texto y su tamaño; después basta con tocar la página.</summary>
    private async Task PrepareTextAsync()
    {
        var texto = await DisplayPromptAsync(
            "Escribir texto",
            "¿Qué quieres escribir?",
            "Siguiente",
            "Cancelar",
            "por ejemplo: PAGADO");

        if (string.IsNullOrWhiteSpace(texto))
        {
            return;
        }

        var tamano = await DisplayPromptAsync(
            "Tamaño",
            "Altura de la letra, en puntos",
            "Listo",
            "Cancelar",
            "12",
            keyboard: Keyboard.Numeric);

        _tamanoPendiente = double.TryParse(tamano, NumberStyles.Any, CultureInfo.CurrentCulture, out var valor)
            && valor is > 2 and < 200
                ? valor
                : 12;

        _textoPendiente = texto;
        _modoEdicion = "texto";
        _pendiente = null;
        ActualizarIndicador();
        _estado.Text = "Toca la página donde quieres escribir el texto.";
    }

    private void PrepareCover()
    {
        _modoEdicion = "tapar";
        _pendiente = null;
        ActualizarIndicador();
        _estado.Text = "Toca lo que quieras tapar: se cubrirá con un rectángulo blanco.";
    }

    /// <summary>Recorta la página a la zona marcada con dos toques (esquinas opuestas).</summary>
    private void PrepareCrop()
    {
        _modoEdicion = "recortar";
        _pendiente = null;
        ActualizarIndicador();
        _esquinaRecorte = null;
        _estado.Text = "Toca una esquina de la zona que quieres conservar; después, la esquina opuesta.";
    }

    private async Task PlaceCropAsync(
        int pageIndex,
        Point? posicion,
        int anchoPintado,
        int altoPintado,
        (float Izquierda, float Abajo, float Derecha, float Arriba)? zonaArrastrada = null)
    {
        if (posicion is null && zonaArrastrada is null)
        {
            return;
        }

        if (zonaArrastrada is null && (anchoPintado <= 0 || altoPintado <= 0))
        {
            return;
        }

        double izquierda, derecha, arriba, abajo;

        if (zonaArrastrada is { } z)
        {
            izquierda = z.Izquierda * 100;
            derecha = z.Derecha * 100;
            arriba = (1 - z.Arriba) * 100;
            abajo = (1 - z.Abajo) * 100;
        }
        else
        {
            var x = posicion!.Value.X / anchoPintado * 100;
            var y = posicion.Value.Y / altoPintado * 100;

            if (_esquinaRecorte is null || _paginaRecorte != pageIndex)
            {
                _paginaRecorte = pageIndex;
                _esquinaRecorte = new Point(x, y);
                _estado.Text = "Primera esquina marcada. Toca la esquina opuesta para cerrar el recorte.";
                return;
            }

            var primera = _esquinaRecorte.Value;
            izquierda = Math.Min(primera.X, x);
            derecha = Math.Max(primera.X, x);
            arriba = Math.Min(primera.Y, y);
            abajo = Math.Max(primera.Y, y);
        }

        if (derecha - izquierda < 3 || abajo - arriba < 3)
        {
            _estado.Text = "La zona es demasiado pequeña. Marca una zona más amplia.";
            return;
        }

        _esquinaRecorte = null;
        _modoEdicion = null;
        ActualizarIndicador();

        if (_totalPaginas > 1)
        {
            var seguir = await DisplayAlertAsync(
                "Recortar la página",
                $"Se quedará solo la zona marcada de la página {pageIndex + 1}; el documento abierto pasará a una página. El archivo original no se toca.",
                "Recortar",
                "Cancelar");

            if (!seguir)
            {
                _estado.Text = "Recorte cancelado.";
                return;
            }
        }

        try
        {
            _estado.Text = "Recortando…";
            await Task.Yield();

            double anchoPagina;
            double altoPagina;
            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(pageIndex);
                anchoPagina = pagina.Width;
                altoPagina = pagina.Height;
            }

            var zona = new PdfRect(
                izquierda / 100 * anchoPagina,
                arriba / 100 * altoPagina,
                (derecha - izquierda) / 100 * anchoPagina,
                (abajo - arriba) / 100 * altoPagina);

            _contenido = LabelExtractor.CropPage(_contenido, pageIndex, zona, _clave);
            _paginaActual = 0;
            _pintadas.Clear();

            await RenderAsync();

            var anchoIn = zona.Width / LabelSize.PointsPerInch;
            var altoIn = zona.Height / LabelSize.PointsPerInch;
            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"Página recortada a {anchoIn:0.##} × {altoIn:0.##} in. Usa «Más → Compartir el PDF» para guardarla.");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo recortar: {exception.Message}";
        }
    }

    /// <summary>
    /// Escribe el texto en el punto tocado y, si había algo debajo, lo tapa primero:
    /// así se corrige el documento sin reescribirlo entero.
    /// </summary>
    private async Task PlaceTextAsync(int pageIndex, Point? posicion, int anchoPintado, int altoPintado)
    {
        if (posicion is null || anchoPintado <= 0 || altoPintado <= 0)
        {
            return;
        }

        try
        {
            _estado.Text = "Escribiendo…";
            await Task.Yield();

            var lineas = _textoPendiente.Replace("\r", string.Empty).Split('\n');
            var altoLinea = _tamanoPendiente * 1.25;
            var altoCaja = Math.Max(altoLinea * lineas.Length, altoLinea) + (_tamanoPendiente * 0.4);

            using var documento = PdfiumDocument.Load(_contenido, _clave);
            using var pagina = documento.LoadPage(pageIndex);

            var x = posicion.Value.X / anchoPintado * pagina.Width;
            var yArriba = posicion.Value.Y / altoPintado * pagina.Height;

            var margen = pagina.Width * 0.04;
            var izquierda = Math.Clamp(x - margen, 0, Math.Max(0, pagina.Width - margen * 2));
            var derecha = Math.Min(pagina.Width, izquierda + (pagina.Width * 0.6));
            var arriba = Math.Clamp(yArriba, 0, Math.Max(0, pagina.Height - altoCaja));

            var area = new EditArea(pageIndex, izquierda, arriba, derecha, arriba + altoCaja);

            _contenido = PdfStamping.WriteText(_contenido, area, lineas, _tamanoPendiente, password: _clave);
            _modoEdicion = null;
            _textoPendiente = string.Empty;
            ActualizarIndicador();

            await RenderPaginaAsync(pageIndex);
            _estado.Text = $"Texto escrito en la página {pageIndex + 1}. Usa «Más → Compartir el PDF» para guardarlo.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo escribir: {exception.Message}";
        }
    }

    /// <summary>Tapa con blanco un recuadro alrededor del punto tocado.</summary>
    private async Task PlaceCoverAsync(
        int pageIndex,
        Point? posicion,
        int anchoPintado,
        int altoPintado,
        (float Izquierda, float Abajo, float Derecha, float Arriba)? zona = null)
    {
        if (posicion is null && zona is null)
        {
            return;
        }

        if (zona is null && (anchoPintado <= 0 || altoPintado <= 0))
        {
            return;
        }

        try
        {
            _estado.Text = "Tapando…";
            await Task.Yield();

            using var documento = PdfiumDocument.Load(_contenido, _clave);
            using var pagina = documento.LoadPage(pageIndex);

            double izquierda, arriba, derecha, abajo;

            if (zona is { } z)
            {
                // ZonaArrastrada da fracciones con el cero abajo; EditArea las
                // espera con el cero arriba, así que se invierte la Y.
                izquierda = z.Izquierda * pagina.Width;
                derecha = z.Derecha * pagina.Width;
                arriba = (1 - z.Arriba) * pagina.Height;
                abajo = (1 - z.Abajo) * pagina.Height;
            }
            else
            {
                var x = posicion!.Value.X / anchoPintado * pagina.Width;
                var y = posicion.Value.Y / altoPintado * pagina.Height;

                var ancho = Math.Min(pagina.Width * 0.5, 260);
                var alto = Math.Max(14, ancho * 0.12);

                izquierda = Math.Clamp(x - (ancho / 2), 0, Math.Max(0, pagina.Width - ancho));
                arriba = Math.Clamp(y - (alto / 2), 0, Math.Max(0, pagina.Height - alto));
                derecha = izquierda + ancho;
                abajo = arriba + alto;
            }

            var area = new EditArea(pageIndex, izquierda, arriba, derecha, abajo);

            _contenido = PdfStamping.Cover(_contenido, area, password: _clave);

            await RenderPaginaAsync(pageIndex);
            _estado.Text = $"Zona tapada en la página {pageIndex + 1}. Puedes tapar otra o escribir encima.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo tapar: {exception.Message}";
        }
    }

    /// <summary>
    /// Redacta de verdad: al marcar la zona con dos toques, el contenido que cae dentro se
    /// borra del archivo (no se tapa) y el hueco queda en negro.
    /// </summary>
    private void PrepareRedaction()
    {
        _modoEdicion = "redactar";
        _pendiente = null;
        _esquinaRecorte = null;
        ActualizarIndicador();
        _estado.Text = "Toca una esquina de lo que quieres eliminar; después, la esquina opuesta.";
    }

    private async Task PlaceRedactionAsync(
        int pageIndex,
        Point? posicion,
        int anchoPintado,
        int altoPintado,
        (float Izquierda, float Abajo, float Derecha, float Arriba)? zonaArrastrada = null)
    {
        if (posicion is null && zonaArrastrada is null)
        {
            return;
        }

        if (zonaArrastrada is null && (anchoPintado <= 0 || altoPintado <= 0))
        {
            return;
        }

        double izquierda, derecha, arriba, abajo;

        if (zonaArrastrada is { } z)
        {
            izquierda = z.Izquierda * 100;
            derecha = z.Derecha * 100;
            arriba = (1 - z.Arriba) * 100;
            abajo = (1 - z.Abajo) * 100;
            _esquinaRecorte = null;
        }
        else
        {
            var x = posicion!.Value.X / anchoPintado * 100;
            var y = posicion.Value.Y / altoPintado * 100;

            if (_esquinaRecorte is null || _paginaRecorte != pageIndex)
            {
                _paginaRecorte = pageIndex;
                _esquinaRecorte = new Point(x, y);
                _estado.Text = "Primera esquina marcada. Toca la esquina opuesta para redactar.";
                return;
            }

            var primera = _esquinaRecorte.Value;
            izquierda = Math.Min(primera.X, x);
            derecha = Math.Max(primera.X, x);
            arriba = Math.Min(primera.Y, y);
            abajo = Math.Max(primera.Y, y);
            _esquinaRecorte = null;
        }

        if (derecha - izquierda < 2 || abajo - arriba < 1)
        {
            _estado.Text = "La zona es demasiado pequeña. Marca una zona más amplia.";
            return;
        }

        var seguir = await DisplayAlertAsync(
            "Redactar la zona",
            $"Se borrará el contenido que hay dentro de la zona de la página {pageIndex + 1}. Esto no se puede deshacer: guarda antes una copia si la necesitas.",
            "Redactar",
            "Cancelar");

        if (!seguir)
        {
            _estado.Text = "Redacción cancelada.";
            return;
        }

        try
        {
            _estado.Text = "Borrando el contenido…";
            await Task.Yield();

            double anchoPagina;
            double altoPagina;
            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(pageIndex);
                anchoPagina = pagina.Width;
                altoPagina = pagina.Height;
            }

            // Los porcentajes vienen con el cero arriba; RedactionArea trabaja en
            // coordenadas PDF (cero abajo), así que se invierte la Y.
            var area = new RedactionArea(
                pageIndex,
                izquierda / 100 * anchoPagina,
                (100 - abajo) / 100 * altoPagina,
                derecha / 100 * anchoPagina,
                (100 - arriba) / 100 * altoPagina);

            var contenido = _contenido;
            var clave = _clave;
            var (borrados, salida) = await Task.Run(() =>
            {
                var cuantos = PdfStamping.Redact(contenido, [area], out var resultado, clave);
                return (cuantos, resultado);
            });

            _contenido = salida;

            await RenderPaginaAsync(pageIndex);

            _estado.Text = borrados == 0
                ? $"No había contenido dentro de la zona de la página {pageIndex + 1}: solo se puso el recuadro negro."
                : $"Redactado: {borrados} objeto(s) borrados de la página {pageIndex + 1}. El texto ya no se puede extraer.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo redactar: {exception.Message}";
        }
    }

    /// <summary>Lo que se aplica al documento entero: formularios, contraseña, peso y marcas.</summary>
    private async Task DocumentoSeguridadAsync()
    {
        var opcion = await DisplayActionSheetAsync(
            "Documento y seguridad",
            "Cancelar",
            null,
            "Rellenar el formulario",
            "Aplanar el formulario",
            "Exportar los datos del formulario",
            "Importar datos de un formulario",
            "Proteger con contraseña",
            "Quitar la contraseña",
            "Comprimir el PDF",
            "Poner una marca de agua",
            "Numerar las páginas");

        switch (opcion)
        {
            case "Rellenar el formulario":
                await FillFormAsync();
                break;
            case "Aplanar el formulario":
                FlattenForm();
                break;
            case "Exportar los datos del formulario":
                await ExportFdfAsync();
                break;
            case "Importar datos de un formulario":
                await ImportFdfAsync();
                break;
            case "Proteger con contraseña":
                await ProtectAsync();
                break;
            case "Quitar la contraseña":
                await UnprotectAsync();
                break;
            case "Comprimir el PDF":
                await CompressAsync();
                break;
            case "Poner una marca de agua":
                await WatermarkAsync();
                break;
            case "Numerar las páginas":
                await NumberPagesAsync();
                break;
        }
    }

    /// <summary>Lista los campos del formulario y deja escribir los nuevos valores.</summary>
    private async Task FillFormAsync()
    {
        try
        {
            var contenido = _contenido;
            var clave = _clave;
            var campos = await Task.Run(() => PdfPageOperations.GetFormFields(contenido, clave));

            if (campos.Count == 0)
            {
                _estado.Text = "Este documento no tiene campos de formulario.";
                return;
            }

            var formulario = new FormFieldsPage(_nombre, campos);
            await Navigation.PushModalAsync(formulario);
            var valores = await formulario.Result;

            if (valores is null || valores.Count == 0)
            {
                _estado.Text = "No has cambiado ningún campo.";
                return;
            }

            var relleno = await Task.Run(() => PdfPageOperations.FillForm(contenido, valores, out _, clave));
            _contenido = relleno;
            await RenderAsync();
            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"Formulario rellenado: {valores.Count} campo(s). Los valores quedan guardados en el PDF; el visor no redibuja los campos, así que se ven al abrirlo en tu lector.");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo rellenar el formulario: {exception.Message}";
        }
    }

    /// <summary>Fija las anotaciones y los campos: dejan de poder editarse.</summary>
    private void FlattenForm()
    {
        try
        {
            _estado.Text = "Aplanando…";
            var contenido = _contenido;
            var aplanadas = PdfStamping.FlattenForm(contenido, out var resultado, _clave);

            if (aplanadas == 0)
            {
                _estado.Text = "No había nada que aplanar.";
                return;
            }

            _contenido = resultado;
            _ = RenderAsync();
            _estado.Text = $"Formulario aplanado en {aplanadas} página(s): ya no se puede editar.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo aplanar: {exception.Message}";
        }
    }

    /// <summary>Guarda los valores del formulario en un FDF, que entienden Acrobat y Foxit.</summary>
    private async Task ExportFdfAsync()
    {
        try
        {
            var contenido = _contenido;
            var clave = _clave;
            var campos = await Task.Run(() => PdfPageOperations.GetFormFields(contenido, clave));

            if (campos.Count == 0)
            {
                _estado.Text = "Este documento no tiene campos que guardar.";
                return;
            }

            var fdf = Fdf.Write(campos);
            await ShareAsync(fdf, $"{Path.GetFileNameWithoutExtension(_nombre)}-formulario.fdf");
            _estado.Text = $"Datos de {campos.Count} campo(s) listos para guardar o enviar.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudieron exportar los datos: {exception.Message}";
        }
    }

    /// <summary>Rellena el formulario con los valores de un FDF que elija el usuario.</summary>
    private async Task ImportFdfAsync()
    {
        try
        {
            var archivo = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Elige el archivo FDF" });
            if (archivo is null)
            {
                return;
            }

            using var origen = await archivo.OpenReadAsync();
            using var memoria = new MemoryStream();
            await origen.CopyToAsync(memoria);

            var valores = Fdf.Read(memoria.ToArray());
            if (valores.Count == 0)
            {
                _estado.Text = "Ese archivo no trae datos de formulario.";
                return;
            }

            var contenido = _contenido;
            var clave = _clave;
            _contenido = await Task.Run(() => PdfPageOperations.FillForm(contenido, valores, out _, clave));
            await RenderAsync();
            _estado.Text = $"Datos importados: {valores.Count} campo(s).";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudieron importar los datos: {exception.Message}";
        }
    }

    /// <summary>Cifra el documento con AES-256 y una contraseña de apertura.</summary>
    private async Task ProtectAsync()
    {
        if (_clave is not null)
        {
            _estado.Text = "Este documento ya está protegido con contraseña.";
            return;
        }

        var clave = await DisplayPromptAsync(
            "Proteger con contraseña",
            "Contraseña para abrir el PDF",
            "Seguir",
            "Cancelar",
            "mínimo 4 caracteres",
            40);

        if (string.IsNullOrWhiteSpace(clave))
        {
            return;
        }

        if (clave.Length < 4)
        {
            _estado.Text = "La contraseña necesita al menos 4 caracteres.";
            return;
        }

        var repetida = await DisplayPromptAsync(
            "Repite la contraseña",
            "Escríbela otra vez para asegurarte",
            "Proteger",
            "Cancelar",
            "contraseña",
            40);

        if (!string.Equals(clave, repetida, StringComparison.Ordinal))
        {
            _estado.Text = "Las contraseñas no coinciden; no se ha cambiado nada.";
            return;
        }

        var permisos = await DisplayActionSheetAsync(
            "Sin la contraseña, ¿qué se puede hacer?",
            "Cancelar",
            null,
            "Todo",
            "Solo leer (ni copiar ni editar)");

        if (permisos is null or "Cancelar")
        {
            return;
        }

        try
        {
            _estado.Text = "Cifrando con AES-256…";
            await Task.Yield();

            var contenido = _contenido;
            var opciones = permisos == "Todo" ? PdfPermissions.All : PdfPermissions.ReadOnly;
            var protegido = await Task.Run(() => PdfProtector.Protect(contenido, clave, null, opciones));

            // El documento abierto se queda como estaba: así se puede seguir editando y, si
            // hace falta, volver a protegerlo. Lo que se guarda es la copia cifrada.
            await RenderAsync();
            await ShareAsync(protegido, NombreConSufijo("-protegido"));

            _estado.Text = "Copia protegida con AES-256 lista para guardar. El documento abierto sigue sin contraseña para que puedas seguir editándolo.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo proteger: {exception.Message}";
        }
    }

    /// <summary>Quita la contraseña de un documento que ya está abierto con ella.</summary>
    private async Task UnprotectAsync()
    {
        if (_clave is null)
        {
            _estado.Text = "Este documento no está protegido con contraseña.";
            return;
        }

        try
        {
            _estado.Text = "Quitando la contraseña…";
            await Task.Yield();

            var contenido = _contenido;
            var clave = _clave;
            _contenido = await Task.Run(() => PdfProtector.RemoveProtection(contenido, clave));
            _clave = null;

            await RenderAsync();
            _estado.Text = "Contraseña y cifrado quitados. Comparte el PDF para guardarlo sin clave.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo quitar la contraseña: {exception.Message}";
        }
    }

    /// <summary>Limpia objetos y datos que sobran y dice cuánto se ha ahorrado.</summary>
    private async Task CompressAsync()
    {
        try
        {
            _estado.Text = "Comprimiendo…";
            await Task.Yield();

            var contenido = _contenido;
            var clave = _clave;
            var (resultado, ahorrado) = await Task.Run(() =>
            {
                var bytes = PdfOptimizer.Rewrite(contenido, out var ahorro, clave);
                return (bytes, ahorro);
            });

            if (ahorrado <= 0)
            {
                _estado.Text = "El documento ya estaba limpio: no se ha podido quitar nada.";
                return;
            }

            _contenido = resultado;
            await RenderAsync();

            var antes = contenido.Length / 1024.0;
            var ahora = resultado.Length / 1024.0;
            _estado.Text = string.Create(
                CultureInfo.CurrentCulture,
                $"Comprimido: de {antes:0} KB a {ahora:0} KB.");
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo comprimir: {exception.Message}";
        }
    }

    /// <summary>Pone un texto en diagonal, transparente, encima de todas las páginas.</summary>
    private async Task WatermarkAsync()
    {
        var texto = await DisplayPromptAsync(
            "Marca de agua",
            "Texto que aparecerá en diagonal sobre las páginas",
            "Poner",
            "Cancelar",
            "por ejemplo: COPIA",
            40);

        if (string.IsNullOrWhiteSpace(texto))
        {
            return;
        }

        try
        {
            _estado.Text = "Poniendo la marca de agua…";
            await Task.Yield();

            var contenido = _contenido;
            var clave = _clave;
            var opciones = new WatermarkOptions { Text = texto };
            _contenido = await Task.Run(() => PdfStamping.AddWatermark(contenido, opciones, clave));

            await RenderAsync();
            _estado.Text = $"Marca de agua «{texto}» puesta en todas las páginas.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo poner la marca: {exception.Message}";
        }
    }

    /// <summary>Numera las páginas abajo al centro, con el formato «n / total».</summary>
    private async Task NumberPagesAsync()
    {
        var formato = await DisplayPromptAsync(
            "Numerar las páginas",
            "Usa {n} para el número y {total} para el total",
            "Numerar",
            "Cancelar",
            "{n} / {total}",
            40,
            initialValue: "{n} / {total}");

        if (formato is null)
        {
            return;
        }

        // Si se deja vacío se usa el formato de siempre.
        if (string.IsNullOrWhiteSpace(formato))
        {
            formato = "{n} / {total}";
        }

        try
        {
            _estado.Text = "Numerando…";
            await Task.Yield();

            var contenido = _contenido;
            var clave = _clave;
            var opciones = new PageNumberOptions { Format = formato };
            _contenido = await Task.Run(() => PdfStamping.AddPageNumbers(contenido, opciones, clave));

            await RenderAsync();
            _estado.Text = "Páginas numeradas abajo al centro.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo numerar: {exception.Message}";
        }
    }

    /// <summary>Nombre de archivo con un sufijo antes de la extensión.</summary>
    private string NombreConSufijo(string sufijo)
        => $"{Path.GetFileNameWithoutExtension(_nombre)}{sufijo}.pdf";

    /// <summary>
    /// Carácter del texto más cercano a un punto: primero el que pisa o roza el
    /// propio motor (IndexAt); si el dedo se quedó fuera, el más próximo. Con
    /// <paramref name="permitirLejano"/> en false solo vale si está cerca.
    /// </summary>
    private static int IndiceTexto(PdfTextLayout layout, double x, double y, bool permitirLejano)
    {
        var indice = layout.IndexAt(x, y);
        if (indice >= 0)
        {
            return indice;
        }

        var mejor = -1;
        var mejorPeso = double.MaxValue;

        for (var i = 0; i < layout.Count; i++)
        {
            var caja = layout.BoxAt(i);
            if (caja.IsEmpty)
            {
                continue;
            }

            // La cercanía vertical pesa más: decide en qué línea cae el punto.
            var peso = (caja.DistanceY(y) * 6) + caja.DistanceX(x);
            if (peso < mejorPeso)
            {
                mejorPeso = peso;
                mejor = i;
            }
        }

        return permitirLejano || mejorPeso <= 48 ? mejor : -1;
    }

    /// <summary>
    /// Resalta, subraya o tacha el texto que hay entre dos puntos, renglón a renglón
    /// y pegado a las letras (como en Word). Un toque marca la palabra que hay bajo
    /// el dedo; un arrastre marca de la primera a la última letra.
    /// Devuelve false si la página no tiene texto que marcar (entonces se marca la
    /// zona arrastrada, como antes).
    /// </summary>
    private async Task<bool> MarcarTextoAsync(
        int pageIndex,
        Point inicio,
        Point fin,
        bool esToque,
        int anchoPintado,
        int altoPintado)
    {
        var tipo = _pendiente;
        if (tipo is not (AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut)
            || anchoPintado <= 0 || altoPintado <= 0)
        {
            return false;
        }

        try
        {
            var contenido = _contenido;
            var clave = _clave;

            var marca = tipo.Value switch
            {
                AnnotationKind.Highlight => PdfStamping.PageMark.Highlight,
                AnnotationKind.Underline => PdfStamping.PageMark.Underline,
                _ => PdfStamping.PageMark.StrikeOut,
            };

            var (rojo, verde, azul) = AnnotationBridge.DescomponerColor(ColorForKind(tipo.Value));

            var resultado = await Task.Run(() =>
            {
                using var documento = PdfiumDocument.Load(contenido, clave);

                if (pageIndex < 0 || pageIndex >= documento.PageCount)
                {
                    return ((byte[]?)null, 0);
                }

                double ancho;
                double alto;
                using (var pagina = documento.LoadPage(pageIndex))
                {
                    ancho = pagina.Width;
                    alto = pagina.Height;
                }

                // Los recuadros del texto y los toques comparten el mismo espacio:
                // puntos PDF con el origen arriba a la izquierda, tal y como se ve
                // la página (con su rotación aplicada).
                var layout = documento.GetTextLayout(pageIndex);
                if (layout.Count == 0)
                {
                    return ((byte[]?)null, 0);
                }

                var x1 = inicio.X / anchoPintado * ancho;
                var y1 = inicio.Y / altoPintado * alto;
                var primero = IndiceTexto(layout, x1, y1, permitirLejano: false);
                if (primero < 0)
                {
                    return ((byte[]?)null, 0);
                }

                int desde;
                int hasta;

                if (esToque)
                {
                    // Un toque marca la palabra entera, como el doble clic del PC.
                    var palabra = layout.WordAt(primero);
                    desde = palabra.Start;
                    hasta = palabra.Start + palabra.Length;
                }
                else
                {
                    // El final del arrastre vale aunque se salga del texto: se pega
                    // a la última letra más cercana (así se marca hasta el final de
                    // la línea o del párrafo sin precisión de cirujano).
                    var x2 = fin.X / anchoPintado * ancho;
                    var y2 = fin.Y / altoPintado * alto;
                    var segundo = IndiceTexto(layout, x2, y2, permitirLejano: true);
                    if (segundo < 0)
                    {
                        return ((byte[]?)null, 0);
                    }

                    // Vale arrastrar en cualquier dirección.
                    desde = Math.Min(primero, segundo);
                    hasta = Math.Max(primero, segundo) + 1;
                }

                var cajas = layout.RectanglesByLine(desde, Math.Max(0, hasta - desde));
                var areas = cajas
                    .Where(caja => !caja.IsEmpty)
                    .Select(caja => (caja.Left, caja.Top, caja.Right, caja.Bottom))
                    .ToList();

                if (areas.Count == 0)
                {
                    return ((byte[]?)null, 0);
                }

                // Una sola pasada para todas las líneas: el motor ya une los trozos
                // de un mismo renglón y recorta los solapes con marcas anteriores.
                var pdf = PdfStamping.MarkMany(contenido, pageIndex, areas, marca, rojo, verde, azul, 1.5, clave);
                return (pdf, areas.Count);
            });

            if (resultado.Item1 is null)
            {
                return false;
            }

            _contenido = resultado.Item1;
            await RenderPaginaAsync(pageIndex);
            _estado.Text = tipo.Value switch
            {
                AnnotationKind.Highlight => $"Texto resaltado en la página {pageIndex + 1}. Puedes seguir marcando.",
                AnnotationKind.Underline => $"Texto subrayado en la página {pageIndex + 1}. Puedes seguir marcando.",
                _ => $"Texto tachado en la página {pageIndex + 1}. Puedes seguir marcando.",
            };
            return true;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo marcar el texto: {exception.Message}";
            return true;
        }
    }

    private async Task PlaceAnnotationAsync(
        int pageIndex,
        Point? posicion,
        int anchoPintado,
        int altoPintado,
        (float Izquierda, float Abajo, float Derecha, float Arriba)? zona = null)
    {
        var tipo = _pendiente;
        if (tipo is null || (posicion is null && zona is null))
        {
            return;
        }

        if (zona is null && (anchoPintado <= 0 || altoPintado <= 0))
        {
            return;
        }

        try
        {
            _estado.Text = "Anotando…";
            await Task.Yield();

            string? texto = null;

            if (tipo.Value == AnnotationKind.Note)
            {
                texto = await DisplayPromptAsync(
                    "Nueva nota",
                    "Escribe el texto de la nota:",
                    "Guardar",
                    "Cancelar",
                    "Texto de la nota",
                    maxLength: 1000);

                if (texto is null)
                {
                    _estado.Text = "Nota cancelada.";
                    return;
                }
            }

            byte[] actualizado;

            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(pageIndex);

                double izquierda, abajo, derecha, arriba;

                if (zona is { } z)
                {
                    izquierda = z.Izquierda * pagina.Width;
                    derecha = z.Derecha * pagina.Width;
                    abajo = z.Abajo * pagina.Height;
                    arriba = z.Arriba * pagina.Height;
                }
                else
                {
                    var x = posicion!.Value.X / anchoPintado * pagina.Width;
                    var y = (1 - (posicion.Value.Y / altoPintado)) * pagina.Height;

                    var ancho = tipo.Value is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut
                        ? Math.Min(160, pagina.Width * 0.45)
                        : Math.Min(180, pagina.Width * 0.35);

                    var alto = tipo.Value is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.StrikeOut
                        ? Math.Max(10, ancho * 0.14)
                        : Math.Max(40, ancho * 0.35);

                    izquierda = Math.Clamp(x - (ancho / 2), 0, Math.Max(0, pagina.Width - ancho));
                    abajo = Math.Clamp(y - (alto / 2), 0, Math.Max(0, pagina.Height - alto));
                    derecha = izquierda + ancho;
                    arriba = abajo + alto;
                }

                // Las marcas y la flecha se pintan dentro del contenido: si no, solo se verían
                // en esta app, porque el motor no genera la apariencia de esas anotaciones.
                if (tipo.Value is AnnotationKind.Highlight
                    or AnnotationKind.Underline
                    or AnnotationKind.StrikeOut
                    or AnnotationKind.Square)
                {
                    var (rojo, verde, azul) = AnnotationBridge.DescomponerColor(ColorForKind(tipo.Value));

                    var marca = tipo.Value switch
                    {
                        AnnotationKind.Highlight => PdfStamping.PageMark.Highlight,
                        AnnotationKind.Underline => PdfStamping.PageMark.Underline,
                        AnnotationKind.StrikeOut => PdfStamping.PageMark.StrikeOut,
                        _ => PdfStamping.PageMark.Box,
                    };

                    var area = new EditArea(
                        pageIndex,
                        izquierda,
                        pagina.Height - arriba,
                        derecha,
                        pagina.Height - abajo);

                    actualizado = PdfStamping.Mark(_contenido, area, marca, rojo, verde, azul, 1.5, _clave);
                }
                else if (tipo.Value == AnnotationKind.Arrow)
                {
                    var (rojo, verde, azul) = AnnotationBridge.DescomponerColor(ColorForKind(tipo.Value));
                    var medio = abajo + ((arriba - abajo) / 2);

                    actualizado = PdfStamping.Arrow(
                        _contenido,
                        pageIndex,
                        izquierda,
                        medio,
                        derecha,
                        medio,
                        rojo,
                        verde,
                        azul,
                        2,
                        _clave);
                }
                else
                {
                    var anotacion = new Annotation
                    {
                        Page = pageIndex,
                        Kind = tipo.Value,
                        Rect = new AnnotationRect(izquierda, abajo, derecha, arriba),
                        Color = ColorForKind(tipo.Value),
                        Contents = tipo.Value == AnnotationKind.Note
                            ? (string.IsNullOrWhiteSpace(texto) ? "Nota" : texto)
                            : null,
                    };

                    if (AnnotationBridge.Apply(documento, [anotacion]) == 0)
                    {
                        throw new InvalidOperationException(
                            "el motor no aceptó la anotación (página fuera de rango o tipo no soportado).");
                    }

                    // Las notas ya las dibuja el motor con su propia apariencia (el sobre
                    // amarillo): pintar además un rectángulo dejaba dos marcas en el mismo sitio.
                    if (tipo.Value != AnnotationKind.Note)
                    {
                        _pintadas.Add(new Pintada(pageIndex, anotacion.Rect, anotacion.Color, null));
                    }

                    actualizado = documento.SaveBytes();
                }
            }

            _contenido = actualizado;

            // La nota es de un solo uso; el resto de anotaciones siguen activas
            // para poder marcar varias seguidas sin volver a elegirlas.
            if (tipo.Value == AnnotationKind.Note)
            {
                _pendiente = null;
            }

            ActualizarIndicador();
            await RenderPaginaAsync(pageIndex);
            _estado.Text = tipo.Value == AnnotationKind.Note
                ? $"Nota añadida en la página {pageIndex + 1}."
                : $"Anotación añadida en la página {pageIndex + 1}. Puedes seguir marcando.";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo anotar: {exception.Message}";
        }
    }

    /// <summary>Una firma con su nombre, tal como se guarda en el teléfono.</summary>
    private sealed record FirmaGuardada(string Nombre, string Trazos);

    private static List<FirmaGuardada> LeerFirmas()
    {
        var texto = Preferences.Default.Get(ClaveFirmas, string.Empty);

        if (string.IsNullOrWhiteSpace(texto))
        {
            var antigua = Preferences.Default.Get(ClaveFirma, string.Empty);
            return string.IsNullOrWhiteSpace(antigua)
                ? []
                : [new FirmaGuardada("Mi firma", antigua)];
        }

        try
        {
            return JsonSerializer.Deserialize<List<FirmaGuardada>>(texto) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void GuardarFirmas(List<FirmaGuardada> firmas)
        => Preferences.Default.Set(ClaveFirmas, JsonSerializer.Serialize(firmas));

    /// <summary>
    /// Firmar: elige una firma guardada o dibuja una nueva (y le pone nombre) y
    /// después basta con tocar la página donde va.
    /// </summary>
    private async Task FirmarAsync()
    {
        var firmas = LeerFirmas();
        var opciones = firmas
            .Select(firma => (firma.Nombre, Trazos: (IReadOnlyList<IReadOnlyList<PointF>>)DeserializarFirma(firma.Trazos)))
            .Where(opcion => opcion.Trazos.Count > 0)
            .ToList();

        var elegida = await FirmasSheet.MostrarAsync(this, opciones);

        if (elegida is not { } indice)
        {
            return;
        }

        IReadOnlyList<IReadOnlyList<PointF>> trazos;

        if (indice < 0)
        {
            var pad = new SignaturePadPage();
            await Navigation.PushModalAsync(pad, false);

            if (!await pad.EsperarAsync())
            {
                return;
            }

            trazos = pad.Trazos.Where(trazo => trazo.Count > 1).ToList();
            if (trazos.Count == 0)
            {
                return;
            }

            var nombre = await DisplayPromptAsync(
                "Guardar la firma",
                "Ponle un nombre para reconocerla la próxima vez:",
                "Guardar",
                "Ahora no",
                "por ejemplo: mi firma",
                40);

            if (!string.IsNullOrWhiteSpace(nombre))
            {
                firmas.Add(new FirmaGuardada(nombre.Trim(), SerializarFirma(trazos)));
                GuardarFirmas(firmas);
            }
        }
        else
        {
            trazos = opciones[indice].Trazos;
        }

        _firmaPendiente = trazos;
        _modoEdicion = "firma";
        _pendiente = null;
        ActualizarIndicador();
        _estado.Text = "Toca la página donde quieras poner la firma.";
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
            _pintadas.Add(new Pintada(paginaActual, rectGuardado, colorFirma, null));
            await RenderPaginaAsync(paginaActual);
            _estado.Text = $"Firmado en la página {paginaActual + 1}: «{texto}».";
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo firmar: {exception.Message}";
        }
    }

    /// <summary>Abre un recuadro para firmar con el dedo y estampa los trazos en el centro de la página.</summary>
    private async Task DrawSignatureAsync()
    {
        var pad = new SignaturePadPage();
        await Navigation.PushModalAsync(pad, false);

        if (!await pad.EsperarAsync())
        {
            return;
        }

        var trazos = pad.Trazos.Where(trazo => trazo.Count > 1).ToList();
        if (trazos.Count == 0)
        {
            return;
        }

        if (await StampStrokesAsync(trazos))
        {
            Preferences.Default.Set(ClaveFirma, SerializarFirma(trazos));
            _estado.Text += " Se ha guardado para la próxima vez («Más → Mi firma guardada»).";
        }
    }

    /// <summary>Estampa otra vez la última firma dibujada en este móvil.</summary>
    private async Task StampSavedSignatureAsync()
    {
        var trazos = DeserializarFirma(Preferences.Default.Get(ClaveFirma, string.Empty));
        if (trazos.Count == 0)
        {
            _estado.Text = "Todavía no has guardado ninguna firma. Usa «Más → Firmar dibujando».";
            return;
        }

        await StampStrokesAsync(trazos);
    }

    /// <summary>Coloca los trazos donde se indique (o en el centro). Devuelve si se pudo.</summary>
    private async Task<bool> StampStrokesAsync(
        IReadOnlyList<IReadOnlyList<PointF>> trazos,
        int? pageIndex = null,
        Point? posicion = null,
        int anchoPintado = 0,
        int altoPintado = 0)
    {
        try
        {
            _estado.Text = "Firmando…";
            await Task.Yield();

            var paginaActual = pageIndex ?? _paginaActual;
            _modoEdicion = null;
            _firmaPendiente = null;
            ActualizarIndicador();
            var puntos = trazos.SelectMany(trazo => trazo).ToList();
            var minX = puntos.Min(p => p.X);
            var maxX = puntos.Max(p => p.X);
            var minY = puntos.Min(p => p.Y);
            var maxY = puntos.Max(p => p.Y);
            var anchoTrazos = Math.Max(1f, maxX - minX);
            var altoTrazos = Math.Max(1f, maxY - minY);

            byte[] actualizado;
            IReadOnlyList<Annotation> firmas;

            using (var documento = PdfiumDocument.Load(_contenido, _clave))
            {
                using var pagina = documento.LoadPage(paginaActual);

                var ancho = Math.Min(pagina.Width * 0.45, 260);
                var alto = Math.Max(12, ancho * (altoTrazos / anchoTrazos));

                double izquierda;
                double abajo;

                if (posicion is { } punto && anchoPintado > 0 && altoPintado > 0)
                {
                    var x = (double)punto.X / anchoPintado * pagina.Width;
                    var y = (1 - ((double)punto.Y / altoPintado)) * pagina.Height;

                    izquierda = Math.Clamp(x - (ancho / 2), 0, Math.Max(0, pagina.Width - ancho));
                    abajo = Math.Clamp(y - (alto / 2), 0, Math.Max(0, pagina.Height - alto));
                }
                else
                {
                    izquierda = (pagina.Width - ancho) / 2;
                    abajo = (pagina.Height - alto) / 2;
                }

                var trazosPdf = trazos
                    .Select(trazo => (IReadOnlyList<InkPoint>)trazo.Select(p => new InkPoint(p.X, p.Y)).ToList())
                    .ToList();

                firmas = InkGeometry.Build(paginaActual, trazosPdf, izquierda, abajo, ancho, alto, "#111111");

                if (AnnotationBridge.Apply(documento, firmas) == 0)
                {
                    throw new InvalidOperationException("el motor no aceptó la firma.");
                }

                actualizado = documento.SaveBytes();
            }

            _contenido = actualizado;
            foreach (var firma in firmas)
            {
                _pintadas.Add(new Pintada(paginaActual, firma.Rect, firma.Color, firma.Points));
            }

            await RenderPaginaAsync(paginaActual);
            _estado.Text = $"Firma colocada en la página {paginaActual + 1}. Guarda para conservarla.";
            return true;
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo firmar: {exception.Message}";
            return false;
        }
    }

    /// <summary>Los trazos se guardan como «x,y;x,y|…», un trazo por barra vertical.</summary>
    private static string SerializarFirma(IReadOnlyList<IReadOnlyList<PointF>> trazos)
        => InkGeometry.ToText(
            trazos
                .Select(trazo => (IReadOnlyList<InkPoint>)trazo.Select(p => new InkPoint(p.X, p.Y)).ToList())
                .ToList());

    private static List<IReadOnlyList<PointF>> DeserializarFirma(string texto)
        => InkGeometry.FromText(texto)
            .Select(trazo => (IReadOnlyList<PointF>)trazo.Select(p => new PointF((float)p.X, (float)p.Y)).ToList())
            .ToList();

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
        var opcion = await PanelHerramientas.MostrarAsync(this, "Anotar", Menus.Anotar);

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
            : $"Toca la página para poner «{opcion}». Sigue activa hasta que elijas otra.";
        ActualizarIndicador();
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
        PantallaCompleta(true);

        // Solo se dibuja la primera vez: al volver de un menú, una firma o un
        // formulario no hace falta renderizar de nuevo (y dos renderizados a la
        // vez duplicaban páginas).
        if (_cargado)
        {
            return;
        }

        try
        {
            await RenderAsync();
            _cargado = true;
        }
        catch (PdfiumException exception) when (exception.IsPasswordError && _clave is null)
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
                _cargado = true;
            }
            catch (Exception error)
            {
                _estado.Text = $"No se pudo abrir «{_nombre}»: {error.Message}";
            }
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo abrir «{_nombre}»: {exception.Message}";
        }
    }

    private async Task RenderAsync()
    {
        // Un solo renderizado a la vez: así un cambio hecho a medias no se mezcla
        // con el anterior y las páginas no salen duplicadas.
        await _render.WaitAsync();
        try
        {
            await RenderInternoAsync();
        }
        finally
        {
            _render.Release();
        }
    }

    /// <summary>Dibuja una página a PNG con las anotaciones de la sesión pintadas encima.</summary>
    private static byte[] DibujarPaginaPng(
        PdfiumDocument documento,
        int pageIndex,
        int anchoPx,
        double paginaAncho,
        double paginaAlto,
        IReadOnlyList<Pintada> pintadas)
    {
        var altoPx = (int)Math.Max(1, paginaAlto * (anchoPx / paginaAncho));
        var buffer = new byte[anchoPx * altoPx * 4];

        using (var pagina = documento.LoadPage(pageIndex))
        {
            pagina.RenderPage(buffer, anchoPx, altoPx, anchoPx * 4);
        }

        // PDFium escribe la anotación pero no genera su apariencia, así que el
        // visor la pinta aquí para que el usuario vea lo que acaba de añadir.
        PintarAnotaciones(buffer, anchoPx, altoPx, paginaAncho, paginaAlto, pageIndex, pintadas);

        using var memoria = new MemoryStream(buffer.Length / 2);
        PngWriter.WriteFromBgra(memoria, buffer, anchoPx, altoPx, anchoPx * 4);
        return memoria.ToArray();
    }

    /// <summary>
    /// Vuelve a dibujar una sola página (tras un trazo, una anotación o un sello) y
    /// cambia su imagen sin vaciar el documento, sin mover el desplazamiento y sin
    /// volver a cargar las demás páginas.
    /// </summary>
    private async Task RenderPaginaAsync(int pageIndex)
    {
        await _render.WaitAsync();
        try
        {
            if (pageIndex < 0 || pageIndex >= _imagenes.Count || pageIndex >= _tamanosBase.Count || _anchoPxRender <= 0)
            {
                return;
            }

            var contenido = _contenido;
            var clave = _clave;
            var anchoPx = _anchoPxRender;
            var pintadas = _pintadas.ToList();

            var png = await Task.Run(() =>
            {
                using var documento = PdfiumDocument.Load(contenido, clave);
                var (anchoPagina, altoPagina) = documento.GetPageSize(pageIndex);
                return DibujarPaginaPng(documento, pageIndex, anchoPx, anchoPagina, altoPagina, pintadas);
            });

            _imagenes[pageIndex].Source = ImageSource.FromStream(() => new MemoryStream(png));
        }
        catch (Exception exception)
        {
            _estado.Text = $"No se pudo actualizar la página: {exception.Message}";
        }
        finally
        {
            _render.Release();
        }
    }

    private async Task RenderInternoAsync()
    {
        _paginas.Clear();
        _imagenes.Clear();
        _tamanosBase.Clear();
        _estado.Text = "Abriendo…";
        await Task.Yield();

        using var documento = PdfiumDocument.Load(_contenido, _clave);

        var info = DeviceDisplay.MainDisplayInfo;
        var densidad = Math.Max(0.1, info.Density);

        // DisplayInfo.Width viene en píxeles físicos: la página se dibuja al ancho
        // de la pantalla menos el margen del lienzo. Así el 100 % de zoom enseña la
        // página entera a lo ancho y el mapa de bits queda a la resolución justa.
        var anchoDips = Math.Max(240.0, (info.Width / densidad) - 24);
        var anchoPx = (int)Math.Min(AnchoMaximo, Math.Round(anchoDips * densidad));
        anchoDips = anchoPx / densidad;
        _anchoPxRender = anchoPx;

        _totalPaginas = documento.PageCount;
        _paginaActual = Math.Clamp(_paginaActual, 0, Math.Max(0, _totalPaginas - 1));
        UpdatePosition();

        var hasta = Math.Min(_totalPaginas, MaximoPaginas);
        var pintadas = _pintadas.ToList();

        for (var i = 0; i < hasta; i++)
        {
            _estado.Text = string.Create(CultureInfo.CurrentCulture, $"Página {i + 1} de {_totalPaginas}…");
            await Task.Yield();

            var (anchoPagina, altoPagina) = documento.GetPageSize(i);
            var altoPx = (int)Math.Max(1, altoPagina * (anchoPx / anchoPagina));
            var altoDips = altoPx / densidad;

            var png = DibujarPaginaPng(documento, i, anchoPx, anchoPagina, altoPagina, pintadas);

            var imagen = new Image
            {
                Source = ImageSource.FromStream(() => new MemoryStream(png)),
                Aspect = Aspect.Fill,
                HorizontalOptions = LayoutOptions.Start,
                WidthRequest = anchoDips,
                HeightRequest = altoDips,
            };

            var indicePagina = i;
            var anchoPintado = (int)Math.Round(anchoDips);
            var altoPintado = (int)Math.Round(altoDips);
            EngancharArrastre(imagen, indicePagina, anchoPintado, altoPintado);

            _tamanosBase.Add((anchoDips, altoDips));
            _paginas.Add(imagen);
            _imagenes.Add(imagen);

            // Deja respirar a la interfaz entre página y página.
            await Task.Yield();
        }

        // Si el usuario estaba ampliando, el nuevo render conserva el zoom.
        AplicarZoom();

        _estado.Text = _totalPaginas > MaximoPaginas
            ? string.Create(CultureInfo.CurrentCulture, $"{_totalPaginas} páginas en el documento (se muestran las {MaximoPaginas} primeras)")
            : string.Empty;
    }
}
