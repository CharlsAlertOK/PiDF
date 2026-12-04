using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace PiDF.Annotations;

/// <summary>
/// Lectura y escritura de XFDF, el formato de intercambio de anotaciones que entienden
/// Adobe Acrobat, Foxit y la mayoría de visores. Es texto XML y no depende del PDF.
/// </summary>
public static class Xfdf
{
    private static readonly XNamespace Ns = "http://ns.adobe.com/xfdf/";

    /// <summary>Convierte las anotaciones en un XFDF listo para guardar o enviar.</summary>
    public static string Write(IEnumerable<Annotation> annotations)
    {
        ArgumentNullException.ThrowIfNull(annotations);

        var lista = new XElement(Ns + "annots");

        foreach (var anotacion in annotations)
        {
            var elemento = new XElement(
                Ns + anotacion.XfdfName,
                new XAttribute("page", anotacion.Page.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("rect", anotacion.Rect.ToString()),
                new XAttribute("color", anotacion.Color),
                new XAttribute("name", anotacion.Id));

            if (anotacion.Opacity is > 0 and < 1)
            {
                elemento.Add(new XAttribute("opacity", anotacion.Opacity.ToString("0.##", CultureInfo.InvariantCulture)));
            }

            if (!string.IsNullOrWhiteSpace(anotacion.Author))
            {
                elemento.Add(new XAttribute("author", anotacion.Author));
            }

            elemento.Add(new XAttribute("date", FormatearFecha(anotacion.CreatedAt)));

            if (anotacion.Points.Count > 0)
            {
                var trazo = string.Join(
                    " ",
                    anotacion.Points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.###},{p.Y:0.###}")));

                elemento.Add(new XElement(Ns + "inklist", new XElement(Ns + "gesture", trazo)));
            }

            if (!string.IsNullOrWhiteSpace(anotacion.Contents))
            {
                elemento.Add(new XElement(Ns + "contents", anotacion.Contents));
            }

            lista.Add(elemento);
        }

        var documento = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(Ns + "xfdf", new XAttribute(XNamespace.Xml + "space", "preserve"), lista));

        var texto = new StringBuilder();
        using (var escritor = new StringWriter(texto, CultureInfo.InvariantCulture))
        {
            documento.Save(escritor, SaveOptions.None);
        }

        return texto.ToString();
    }

    /// <summary>Lee un XFDF y devuelve las anotaciones que contiene.</summary>
    public static IReadOnlyList<Annotation> Read(string xfdf)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(xfdf);

        var documento = XDocument.Parse(xfdf);
        var resultado = new List<Annotation>();

        foreach (var elemento in documento.Descendants())
        {
            var tipo = Annotation.KindFromXfdf(elemento.Name.LocalName);
            if (tipo is null)
            {
                continue;
            }

            if (!AnnotationRect.TryParse((string?)elemento.Attribute("rect"), out var rect))
            {
                continue;
            }

            var pagina = int.TryParse(
                (string?)elemento.Attribute("page"),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var numero)
                ? numero
                : 0;

            var puntos = elemento
                .Descendants()
                .Where(e => e.Name.LocalName == "gesture")
                .SelectMany(e => LeerPuntos(e.Value))
                .ToList();

            resultado.Add(new Annotation
            {
                Id = (string?)elemento.Attribute("name") ?? Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
                Page = Math.Max(0, pagina),
                Kind = tipo.Value,
                Rect = rect,
                Color = (string?)elemento.Attribute("color") ?? "#FFD400",
                Opacity = double.TryParse(
                    (string?)elemento.Attribute("opacity"),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out var opacidad)
                    ? Math.Clamp(opacidad, 0, 1)
                    : 1,
                Author = (string?)elemento.Attribute("author"),
                Contents = elemento.Elements().FirstOrDefault(e => e.Name.LocalName == "contents")?.Value,
                Points = puntos,
                CreatedAt = LeerFecha((string?)elemento.Attribute("date")),
            });
        }

        return resultado;
    }

    /// <summary>Guarda las anotaciones en un archivo XFDF.</summary>
    public static void Save(string path, IEnumerable<Annotation> annotations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        File.WriteAllText(path, Write(annotations), new UTF8Encoding(false));
    }

    /// <summary>Carga las anotaciones de un archivo XFDF.</summary>
    public static IReadOnlyList<Annotation> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Read(File.ReadAllText(path));
    }

    private static IEnumerable<AnnotationPoint> LeerPuntos(string gesto)
    {
        foreach (var par in gesto.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var partes = par.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length != 2)
            {
                continue;
            }

            if (double.TryParse(partes[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(partes[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            {
                yield return new AnnotationPoint(x, y);
            }
        }
    }

    /// <summary>Fecha en el formato de PDF: <c>D:20261204120000Z</c>.</summary>
    private static string FormatearFecha(DateTimeOffset fecha)
        => fecha.UtcDateTime.ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset LeerFecha(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto) || !texto.StartsWith("D:", StringComparison.Ordinal))
        {
            return DateTimeOffset.UtcNow;
        }

        return DateTimeOffset.TryParseExact(
            texto[2..].TrimEnd('Z'),
            "yyyyMMddHHmmss",
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var fecha)
            ? fecha
            : DateTimeOffset.UtcNow;
    }
}
