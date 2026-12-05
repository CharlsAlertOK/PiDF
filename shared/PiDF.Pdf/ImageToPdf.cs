using System.Globalization;
using System.Text;

namespace PiDF.Pdf;

/// <summary>
/// Crea un PDF a partir de imágenes JPEG. El JPEG se incrusta tal cual
/// (<c>/DCTDecode</c>), así que no hay que recomprimir nada y no se pierde calidad.
/// Se escribe el archivo a mano para no depender del motor nativo.
/// </summary>
public static class ImageToPdf
{
    /// <summary>Un PDF con una página por imagen, del tamaño de cada imagen en puntos.</summary>
    public static byte[] FromJpegs(IEnumerable<byte[]> images)
    {
        ArgumentNullException.ThrowIfNull(images);

        var lista = images.ToList();
        if (lista.Count == 0)
        {
            throw new ArgumentException("No hay ninguna imagen.", nameof(images));
        }

        var objetos = new List<byte[]>();
        var contenido = new StringBuilder();

        // 1: catálogo, 2: árbol de páginas. Luego, por imagen: página, contenido e imagen.
        objetos.Add(Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"));
        objetos.Add(Encoding.ASCII.GetBytes(string.Empty)); // se rellena al final

        var hijos = new StringBuilder();

        for (var index = 0; index < lista.Count; index++)
        {
            var (ancho, alto) = ReadJpegSize(lista[index]);
            var numeroPagina = 3 + (index * 3);

            hijos.Append(numeroPagina.ToString(CultureInfo.InvariantCulture)).Append(" 0 R ");

            var pagina = string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {ancho} {alto}] /Resources << /XObject << /Im0 {numeroPagina + 2} 0 R >> >> /Contents {numeroPagina + 1} 0 R >>");

            var flujo = string.Create(
                CultureInfo.InvariantCulture,
                $"q {ancho} 0 0 {alto} 0 0 cm /Im0 Do Q");

            objetos.Add(Encoding.ASCII.GetBytes(pagina));
            objetos.Add(BuildStream(Encoding.ASCII.GetBytes(flujo)));

            var imagen = new List<byte>();
            imagen.AddRange(Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /XObject /Subtype /Image /Width {ancho} /Height {alto} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {lista[index].Length} >>\nstream\n")));
            imagen.AddRange(lista[index]);
            imagen.AddRange(Encoding.ASCII.GetBytes("\nendstream"));

            objetos.Add(imagen.ToArray());
        }

        objetos[1] = Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{hijos.ToString().TrimEnd()}] /Count {lista.Count} >>"));

        _ = contenido;
        return Assemble(objetos);
    }

    /// <summary>Un PDF de una sola página a partir de un JPEG.</summary>
    public static byte[] FromJpeg(byte[] image) => FromJpegs([image]);

    /// <summary>Una página ya rasterizada: el JPEG y el tamaño que debe ocupar en puntos.</summary>
    public sealed record JpegPage(byte[] Data, double WidthPt, double HeightPt);

    /// <summary>
    /// Un PDF con una página por imagen, todas del mismo tamaño en puntos
    /// (por ejemplo carta: 612 × 792) y con la imagen centrada y sin deformar.
    /// Es lo que se usa para convertir fotos o escaneos en un documento.
    /// </summary>
    public static byte[] FromJpegsFitToPage(IEnumerable<byte[]> images, double pageWidthPt, double pageHeightPt)
    {
        ArgumentNullException.ThrowIfNull(images);

        var lista = images.ToList();
        if (lista.Count == 0)
        {
            throw new ArgumentException("No hay ninguna imagen.", nameof(images));
        }

        var anchoPagina = Math.Max(1, pageWidthPt);
        var altoPagina = Math.Max(1, pageHeightPt);

        var objetos = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes(string.Empty), // se rellena al final
        };

        var hijos = new StringBuilder();

        for (var index = 0; index < lista.Count; index++)
        {
            var (anchoPx, altoPx) = ReadJpegSize(lista[index]);
            var numeroPagina = 3 + (index * 3);

            hijos.Append(numeroPagina.ToString(CultureInfo.InvariantCulture)).Append(" 0 R ");

            // Se encaja la imagen dentro de la página conservando su proporción.
            var escala = Math.Min(anchoPagina / anchoPx, altoPagina / altoPx);
            var anchoDibujo = anchoPx * escala;
            var altoDibujo = altoPx * escala;
            var x = (anchoPagina - anchoDibujo) / 2;
            var y = (altoPagina - altoDibujo) / 2;

            var pagina = string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {anchoPagina:0.####} {altoPagina:0.####}] /Resources << /XObject << /Im0 {numeroPagina + 2} 0 R >> >> /Contents {numeroPagina + 1} 0 R >>");

            var flujo = string.Create(
                CultureInfo.InvariantCulture,
                $"q {anchoDibujo:0.####} 0 0 {altoDibujo:0.####} {x:0.####} {y:0.####} cm /Im0 Do Q");

            objetos.Add(Encoding.ASCII.GetBytes(pagina));
            objetos.Add(BuildStream(Encoding.ASCII.GetBytes(flujo)));

            var imagen = new List<byte>();
            imagen.AddRange(Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /XObject /Subtype /Image /Width {anchoPx} /Height {altoPx} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {lista[index].Length} >>\nstream\n")));
            imagen.AddRange(lista[index]);
            imagen.AddRange(Encoding.ASCII.GetBytes("\nendstream"));

            objetos.Add(imagen.ToArray());
        }

        objetos[1] = Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{hijos.ToString().TrimEnd()}] /Count {lista.Count} >>"));

        return Assemble(objetos);
    }

    /// <summary>
    /// Un PDF con una página por imagen, pero con el tamaño de página indicado en puntos
    /// (la imagen se escala para encajar). Es lo que usa la compresión: la página conserva
    /// sus dimensiones y el contenido pesa menos al ir en JPEG.
    /// </summary>
    public static byte[] FromJpegsWithSize(IEnumerable<JpegPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);

        var lista = pages.ToList();
        if (lista.Count == 0)
        {
            throw new ArgumentException("No hay ninguna página.", nameof(pages));
        }

        var objetos = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes(string.Empty), // se rellena al final
        };

        var hijos = new StringBuilder();

        for (var index = 0; index < lista.Count; index++)
        {
            var (anchoPx, altoPx) = ReadJpegSize(lista[index].Data);
            var numeroPagina = 3 + (index * 3);

            hijos.Append(numeroPagina.ToString(CultureInfo.InvariantCulture)).Append(" 0 R ");

            var anchoPt = Math.Max(1, lista[index].WidthPt).ToString("0.####", CultureInfo.InvariantCulture);
            var altoPt = Math.Max(1, lista[index].HeightPt).ToString("0.####", CultureInfo.InvariantCulture);

            var pagina = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {anchoPt} {altoPt}] /Resources << /XObject << /Im0 {numeroPagina + 2} 0 R >> >> /Contents {numeroPagina + 1} 0 R >>";
            var flujo = $"q {anchoPt} 0 0 {altoPt} 0 0 cm /Im0 Do Q";

            objetos.Add(Encoding.ASCII.GetBytes(pagina));
            objetos.Add(BuildStream(Encoding.ASCII.GetBytes(flujo)));

            var imagen = new List<byte>();
            imagen.AddRange(Encoding.ASCII.GetBytes(
                $"<< /Type /XObject /Subtype /Image /Width {anchoPx} /Height {altoPx} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {lista[index].Data.Length} >>\nstream\n"));
            imagen.AddRange(lista[index].Data);
            imagen.AddRange(Encoding.ASCII.GetBytes("\nendstream"));

            objetos.Add(imagen.ToArray());
        }

        objetos[1] = Encoding.ASCII.GetBytes(
            $"<< /Type /Pages /Kids [{hijos.ToString().TrimEnd()}] /Count {lista.Count} >>");

        return Assemble(objetos);
    }

    private static byte[] BuildStream(byte[] datos)
    {
        var cabecera = Encoding.ASCII.GetBytes(
            string.Create(CultureInfo.InvariantCulture, $"<< /Length {datos.Length} >>\nstream\n"));

        var resultado = new List<byte>(cabecera.Length + datos.Length + 12);
        resultado.AddRange(cabecera);
        resultado.AddRange(datos);
        resultado.AddRange(Encoding.ASCII.GetBytes("\nendstream"));
        return resultado.ToArray();
    }

    /// <summary>Ancho y alto en píxeles, leídos del marcador SOF del JPEG.</summary>
    public static (int Width, int Height) ReadJpegSize(byte[] datos)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (datos.Length < 4 || datos[0] != 0xFF || datos[1] != 0xD8)
        {
            throw new InvalidOperationException("El archivo no es un JPEG.");
        }

        var posicion = 2;
        while (posicion + 9 < datos.Length)
        {
            if (datos[posicion] != 0xFF)
            {
                posicion++;
                continue;
            }

            var marcador = datos[posicion + 1];

            // SOF0..SOF3, SOF5..SOF7, SOF9..SOF11, SOF13..SOF15 llevan el tamaño.
            var esSof = marcador is >= 0xC0 and <= 0xCF
                && marcador != 0xC4 && marcador != 0xC8 && marcador != 0xCC;

            if (esSof)
            {
                var alto = (datos[posicion + 5] << 8) | datos[posicion + 6];
                var ancho = (datos[posicion + 7] << 8) | datos[posicion + 8];

                if (ancho > 0 && alto > 0)
                {
                    return (ancho, alto);
                }

                break;
            }

            var longitud = (datos[posicion + 2] << 8) | datos[posicion + 3];
            posicion += longitud > 0 ? longitud + 2 : 2;
        }

        throw new InvalidOperationException("No se pudo leer el tamaño del JPEG.");
    }

    private static byte[] Assemble(List<byte[]> objetos)
    {
        using var salida = new MemoryStream();
        var offsets = new List<int>(objetos.Count);

        Write(salida, "%PDF-1.4\n");

        for (var index = 0; index < objetos.Count; index++)
        {
            offsets.Add((int)salida.Length);
            Write(salida, string.Create(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n"));
            salida.Write(objetos[index]);
            Write(salida, "\nendobj\n");
        }

        var xref = (int)salida.Length;
        Write(salida, string.Create(CultureInfo.InvariantCulture, $"xref\n0 {objetos.Count + 1}\n"));
        Write(salida, "0000000000 65535 f \n");

        foreach (var offset in offsets)
        {
            Write(salida, offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        Write(salida, string.Create(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));

        return salida.ToArray();
    }

    private static void Write(Stream stream, string texto)
    {
        var bytes = Encoding.ASCII.GetBytes(texto);
        stream.Write(bytes);
    }
}
