using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PiDF.App.Shell;

/// <summary>
/// Cursores de las herramientas de dibujo, con la punta del color que se está usando.
/// Windows no trae un cursor de marcador, así que se dibuja aquí y se convierte al formato
/// de cursor (.cur) en memoria.
/// </summary>
public static class ToolCursor
{
    private const int Tamano = 32;

    private static readonly Dictionary<(string Tipo, string Color), Cursor> Cache = [];

    /// <summary>Cursor de marcador (rotulador) con la punta del color indicado.</summary>
    public static Cursor Marcador(string? color) => Obtener("marcador", color);

    /// <summary>Cursor de lápiz con la mina del color indicado.</summary>
    public static Cursor Lapiz(string? color) => Obtener("lapiz", color);

    /// <summary>Cursor de sobre, para colocar una nota.</summary>
    public static Cursor Sobre() => Obtener("sobre", "#FFD400");

    private static Cursor Obtener(string tipo, string? color)
    {
        var clave = (tipo, Normalizar(color));

        if (Cache.TryGetValue(clave, out var guardado))
        {
            return guardado;
        }

        var cursor = Crear(tipo, clave.Item2);
        Cache[clave] = cursor;
        return cursor;
    }

    private static Cursor Crear(string tipo, string colorTexto)
    {
        var color = LeerColor(colorTexto);
        var visual = new DrawingVisual();

        using (var contexto = visual.RenderOpen())
        {
            if (tipo == "marcador")
            {
                DibujarMarcador(contexto, color);
            }
            else if (tipo == "sobre")
            {
                DibujarSobre(contexto);
            }
            else
            {
                DibujarLapiz(contexto, color);
            }
        }

        var mapa = new RenderTargetBitmap(Tamano, Tamano, 96, 96, PixelFormats.Pbgra32);
        mapa.Render(visual);

        // La punta (o la esquina del sobre) es el punto activo del cursor.
        return tipo == "sobre"
            ? new Cursor(new MemoryStream(ACursor(mapa, 3, 3)))
            : new Cursor(new MemoryStream(ACursor(mapa, Tamano / 2, Tamano - 3)));
    }

    private static void DibujarMarcador(DrawingContext contexto, Color color)
    {
        var cuerpo = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x33));
        var franja = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD));
        var punta = new SolidColorBrush(color);
        var borde = new Pen(Brushes.White, 1);

        contexto.DrawRoundedRectangle(cuerpo, borde, new Rect(11, 2, 10, 20), 2, 2);
        contexto.DrawRectangle(franja, null, new Rect(11, 15, 10, 4));

        var triangulo = new StreamGeometry();
        using (var figura = triangulo.Open())
        {
            figura.BeginFigure(new Point(11, 22), isFilled: true, isClosed: true);
            figura.LineTo(new Point(21, 22), isStroked: true, isSmoothJoin: false);
            figura.LineTo(new Point(19, 29), isStroked: true, isSmoothJoin: false);
            figura.LineTo(new Point(13, 29), isStroked: true, isSmoothJoin: false);
        }

        triangulo.Freeze();
        contexto.DrawGeometry(punta, new Pen(Brushes.White, 0.8), triangulo);
    }

    private static void DibujarSobre(DrawingContext contexto)
    {
        var cuerpo = new SolidColorBrush(Color.FromRgb(0xFF, 0xE0, 0x6B));
        var borde = new Pen(new SolidColorBrush(Color.FromRgb(0xB8, 0x86, 0x0B)), 1.2);

        contexto.DrawRoundedRectangle(cuerpo, borde, new Rect(3, 6, 24, 18), 2, 2);

        var solapa = new StreamGeometry();
        using (var figura = solapa.Open())
        {
            figura.BeginFigure(new Point(4, 7), isFilled: false, isClosed: false);
            figura.LineTo(new Point(15, 17), isStroked: true, isSmoothJoin: false);
            figura.LineTo(new Point(26, 7), isStroked: true, isSmoothJoin: false);
        }

        solapa.Freeze();
        contexto.DrawGeometry(null, borde, solapa);
    }

    private static void DibujarLapiz(DrawingContext contexto, Color color)
    {
        var cuerpo = new SolidColorBrush(Color.FromRgb(0xF5, 0xC5, 0x42));
        var abrazadera = new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));
        var madera = new SolidColorBrush(Color.FromRgb(0xE8, 0xCF, 0xA3));
        var mina = new SolidColorBrush(color);
        var borde = new Pen(Brushes.Black, 0.8);

        contexto.DrawRoundedRectangle(cuerpo, borde, new Rect(11, 2, 10, 17), 1.5, 1.5);
        contexto.DrawRectangle(abrazadera, borde, new Rect(11, 17, 10, 4));

        var cuerpoPunta = new StreamGeometry();
        using (var figura = cuerpoPunta.Open())
        {
            figura.BeginFigure(new Point(11, 21), isFilled: true, isClosed: true);
            figura.LineTo(new Point(21, 21), isStroked: true, isSmoothJoin: false);
            figura.LineTo(new Point(16, 27), isStroked: true, isSmoothJoin: false);
        }

        cuerpoPunta.Freeze();
        contexto.DrawGeometry(madera, borde, cuerpoPunta);

        var puntaMina = new StreamGeometry();
        using (var figura = puntaMina.Open())
        {
            figura.BeginFigure(new Point(14, 25), isFilled: true, isClosed: true);
            figura.LineTo(new Point(18, 25), isStroked: true, isSmoothJoin: false);
            figura.LineTo(new Point(16, 29), isStroked: true, isSmoothJoin: false);
        }

        puntaMina.Freeze();
        contexto.DrawGeometry(mina, borde, puntaMina);
    }

    /// <summary>Convierte el dibujo en un archivo .cur con su punto activo (hotspot).</summary>
    private static byte[] ACursor(BitmapSource mapa, int hotspotX, int hotspotY)
    {
        var convertido = new FormatConvertedBitmap(mapa, PixelFormats.Bgra32, null, 0);
        var ancho = mapa.PixelWidth;
        var alto = mapa.PixelHeight;
        var stride = ancho * 4;

        var pixeles = new byte[stride * alto];
        convertido.CopyPixels(pixeles, stride, 0);

        var mascaraStride = ((ancho + 31) / 32) * 4;
        var mascara = mascaraStride * alto;
        var bytesImagen = 40 + (stride * alto) + mascara;

        using var memoria = new MemoryStream();
        using var escritor = new BinaryWriter(memoria);

        // Cabecera del archivo de iconos: tipo 2 = cursor.
        escritor.Write((ushort)0);
        escritor.Write((ushort)2);
        escritor.Write((ushort)1);

        // Entrada del icono: en un cursor, "planos" y "bits" son el punto activo.
        escritor.Write((byte)ancho);
        escritor.Write((byte)alto);
        escritor.Write((byte)0);
        escritor.Write((byte)0);
        escritor.Write((ushort)hotspotX);
        escritor.Write((ushort)hotspotY);
        escritor.Write((uint)bytesImagen);
        escritor.Write((uint)22);

        // BITMAPINFOHEADER con el doble de alto: color arriba y máscara abajo.
        escritor.Write((uint)40);
        escritor.Write(ancho);
        escritor.Write(alto * 2);
        escritor.Write((ushort)1);
        escritor.Write((ushort)32);
        escritor.Write((uint)0);
        escritor.Write((uint)(stride * alto));
        escritor.Write(0);
        escritor.Write(0);
        escritor.Write((uint)0);
        escritor.Write((uint)0);

        // Los píxeles van de abajo arriba.
        for (var fila = alto - 1; fila >= 0; fila--)
        {
            escritor.Write(pixeles, fila * stride, stride);
        }

        escritor.Write(new byte[mascara]);
        escritor.Flush();

        return memoria.ToArray();
    }

    private static Color LeerColor(string? texto)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(texto)
                && ColorConverter.ConvertFromString(texto) is Color color)
            {
                return color;
            }
        }
        catch (FormatException)
        {
            // Si el color no se entiende, se usa el amarillo de siempre.
        }

        return Color.FromRgb(0xFF, 0xD4, 0x00);
    }

    private static string Normalizar(string? color)
        => string.IsNullOrWhiteSpace(color) ? "#FFD400" : color.Trim().ToUpperInvariant();
}
