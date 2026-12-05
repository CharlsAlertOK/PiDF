using System.Globalization;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PiDF.PdfWrite;

/// <summary>Tipo de campo que se puede crear.</summary>
public enum PdfFieldKind
{
    /// <summary>Campo de texto de una línea.</summary>
    Text,

    /// <summary>Casilla de verificación.</summary>
    CheckBox,

    /// <summary>Zona para firmar (campo de firma digital del estándar).</summary>
    Signature,
}

/// <summary>Un campo nuevo que se va a escribir en una página.</summary>
/// <param name="Name">Nombre del campo; es la clave con la que se rellena después.</param>
/// <param name="Kind">Texto o casilla.</param>
/// <param name="Left">Coordenada izquierda en puntos PDF.</param>
/// <param name="Bottom">Coordenada inferior en puntos PDF.</param>
/// <param name="Right">Coordenada derecha en puntos PDF.</param>
/// <param name="Top">Coordenada superior en puntos PDF.</param>
/// <param name="Value">Valor inicial. En una casilla, «sí» o «true» la deja marcada.</param>
public sealed record PdfFieldDefinition(
    string Name,
    PdfFieldKind Kind,
    double Left,
    double Bottom,
    double Right,
    double Top,
    string? Value = null)
{
    /// <summary>Ancho en puntos.</summary>
    public double Width => Math.Abs(Right - Left);

    /// <summary>Alto en puntos.</summary>
    public double Height => Math.Abs(Top - Bottom);
}

/// <summary>
/// Crea campos de formulario dentro de un PDF existente.
/// </summary>
/// <remarks>
/// PDFium no puede crear widgets (`FPDFPage_CreateAnnot` devuelve 0 para ese tipo), y PDFsharp no
/// expone su API de AcroForm, así que el campo se escribe a mano con los objetos de bajo nivel:
/// el widget, su apariencia y las entradas en <c>/Annots</c> y <c>/AcroForm</c>. El resultado se
/// comprueba con PDFium, que lo lee y lo rellena como un campo normal.
/// </remarks>
public static class PdfFormBuilder
{
    /// <summary>Nombre de la fuente estándar que usan los campos.</summary>
    private const string FontResourceName = "/Helv";

    /// <summary>Añade los campos indicados a una página y devuelve el PDF resultante.</summary>
    public static byte[] AddFields(
        byte[] pdf,
        int pageIndex,
        IReadOnlyList<PdfFieldDefinition> fields,
        string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        ArgumentNullException.ThrowIfNull(fields);

        var valid = fields.Where(field => field.Width >= 4 && field.Height >= 4).ToArray();
        if (valid.Length == 0)
        {
            return pdf;
        }

        using var entrada = new MemoryStream(pdf, writable: false);
        using var document = PdfImageStamper.Open(entrada, password);

        if (pageIndex < 0 || pageIndex >= document.PageCount)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }

        var page = document.Pages[pageIndex];
        var font = CreateStandardFont(document);
        var acroForm = GetOrCreateAcroForm(document, font);
        var annots = GetOrCreateAnnots(document, page);

        foreach (var field in valid)
        {
            var widget = field.Kind switch
            {
                PdfFieldKind.CheckBox => CreateCheckBox(document, page, field, font),
                PdfFieldKind.Signature => CreateSignature(document, page, field),
                _ => CreateTextField(document, page, field, font),
            };

            var reference = widget.Reference
                ?? throw new InvalidOperationException("El campo no tiene referencia.");

            annots.Elements.Add(reference);
            acroForm.Fields.Elements.Add(reference);
        }

        return PdfImageStamper.Save(document);
    }

    private static PdfDictionary CreateTextField(
        PdfDocument document,
        PdfPage page,
        PdfFieldDefinition field,
        PdfDictionary font)
    {
        var value = field.Value ?? string.Empty;
        var fontSize = Math.Clamp(field.Height * 0.55, 7, 18);
        var escaped = EscapePdfText(value);

        var content = string.Create(
            CultureInfo.InvariantCulture,
            $"0 g {FontResourceName} {fontSize:0.#} Tf 2 {fontSize * 0.25:0.#} Td ({escaped}) Tj");

        var appearance = CreateAppearance(document, field, content, font);

        var widget = CreateWidget(document, page, field, font);
        widget.Elements.SetName("/FT", "/Tx");
        widget.Elements.SetString("/V", value);

        var appearanceDict = new PdfDictionary(document);
        appearanceDict.Elements.SetReference("/N", appearance);
        widget.Elements["/AP"] = appearanceDict;

        document.Internals.AddObject(widget);
        return widget;
    }

    private static PdfDictionary CreateCheckBox(
        PdfDocument document,
        PdfPage page,
        PdfFieldDefinition field,
        PdfDictionary font)
    {
        var isChecked = IsTrue(field.Value);

        var widget = CreateWidget(document, page, field, font);
        widget.Elements.SetName("/FT", "/Btn");
        widget.Elements.SetName("/V", isChecked ? "/Yes" : "/Off");
        widget.Elements.SetName("/AS", isChecked ? "/Yes" : "/Off");

        var states = new PdfDictionary(document);
        states.Elements.SetReference("/Yes", CreateCheckBoxAppearance(document, field, true, font));
        states.Elements.SetReference("/Off", CreateCheckBoxAppearance(document, field, false, font));

        var appearanceDict = new PdfDictionary(document);
        appearanceDict.Elements["/N"] = states;
        widget.Elements["/AP"] = appearanceDict;

        document.Internals.AddObject(widget);
        return widget;
    }

    /// <summary>Crea el campo de firma: no lleva apariencia, el lector dibuja el hueco.</summary>
    private static PdfDictionary CreateSignature(
        PdfDocument document,
        PdfPage page,
        PdfFieldDefinition field)
    {
        var widget = new PdfDictionary(document);
        widget.Elements.SetName("/Type", "/Annot");
        widget.Elements.SetName("/Subtype", "/Widget");
        widget.Elements.SetName("/FT", "/Sig");
        widget.Elements.SetString("/T", field.Name);
        widget.Elements.SetInteger("/F", 4);
        widget.Elements.SetRectangle(
            "/Rect",
            new PdfRectangle(new XRect(field.Left, field.Bottom, field.Width, field.Height)));
        widget.Elements.SetReference("/P", page);

        document.Internals.AddObject(widget);
        return widget;
    }

    /// <summary>Crea el diccionario del widget con lo común a texto y casilla.</summary>
    private static PdfDictionary CreateWidget(
        PdfDocument document,
        PdfPage page,
        PdfFieldDefinition field,
        PdfDictionary font)
    {
        var widget = new PdfDictionary(document);
        widget.Elements.SetName("/Type", "/Annot");
        widget.Elements.SetName("/Subtype", "/Widget");
        widget.Elements.SetString("/T", field.Name);
        widget.Elements.SetInteger("/F", 4);

        // /DA es la apariencia por defecto que usan los visores al editar el campo.
        widget.Elements.SetString(
            "/DA",
            string.Create(
                CultureInfo.InvariantCulture,
                $"{FontResourceName} {Math.Clamp(field.Height * 0.55, 7, 18):0.#} Tf 0 g"));

        widget.Elements.SetRectangle(
            "/Rect",
            new PdfRectangle(new XRect(field.Left, field.Bottom, field.Width, field.Height)));

        widget.Elements.SetReference("/P", page);

        _ = font;
        return widget;
    }

    private static PdfDictionary CreateAppearance(
        PdfDocument document,
        PdfFieldDefinition field,
        string content,
        PdfDictionary font)
    {
        var appearance = new PdfDictionary(document);
        appearance.Elements.SetName("/Type", "/XObject");
        appearance.Elements.SetName("/Subtype", "/Form");
        appearance.Elements.SetInteger("/FormType", 1);
        appearance.Elements.SetRectangle("/BBox", new PdfRectangle(new XRect(0, 0, field.Width, field.Height)));
        appearance.CreateStream(Encoding.ASCII.GetBytes(content));
        appearance.Elements["/Resources"] = FontResources(document, font);

        document.Internals.AddObject(appearance);
        return appearance;
    }

    private static PdfDictionary CreateCheckBoxAppearance(
        PdfDocument document,
        PdfFieldDefinition field,
        bool isChecked,
        PdfDictionary font)
    {
        var size = field.Width;
        var content = new StringBuilder();

        // Marco.
        content.Append(CultureInfo.InvariantCulture, $"0.4 g 0.5 w 1 1 {size - 2:0.#} {size - 2:0.#} re S\n");

        if (isChecked)
        {
            // Una cruz dentro del marco.
            content.Append(CultureInfo.InvariantCulture, $"0 g 1.5 w 2 2 m {size - 2:0.#} {size - 2:0.#} l S\n");
            content.Append(CultureInfo.InvariantCulture, $"2 {size - 2:0.#} m {size - 2:0.#} 2 l S\n");
        }

        var appearance = new PdfDictionary(document);
        appearance.Elements.SetName("/Type", "/XObject");
        appearance.Elements.SetName("/Subtype", "/Form");
        appearance.Elements.SetInteger("/FormType", 1);
        appearance.Elements.SetRectangle("/BBox", new PdfRectangle(new XRect(0, 0, field.Width, field.Height)));
        appearance.CreateStream(Encoding.ASCII.GetBytes(content.ToString()));
        appearance.Elements["/Resources"] = FontResources(document, font);

        document.Internals.AddObject(appearance);
        return appearance;
    }

    private static PdfDictionary FontResources(PdfDocument document, PdfDictionary font)
    {
        var resources = new PdfDictionary(document);
        var fonts = new PdfDictionary(document);
        fonts.Elements.SetReference(FontResourceName, font);
        resources.Elements["/Font"] = fonts;
        return resources;
    }

    /// <summary>Helvetica, que todos los lectores tienen y no hay que incrustar.</summary>
    private static PdfDictionary CreateStandardFont(PdfDocument document)
    {
        var font = new PdfDictionary(document);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/Type1");
        font.Elements.SetName("/BaseFont", "/Helvetica");
        font.Elements.SetName("/Encoding", "/WinAnsiEncoding");
        document.Internals.AddObject(font);
        return font;
    }

    private static (PdfDictionary Form, PdfArray Fields) GetOrCreateAcroForm(
        PdfDocument document,
        PdfDictionary font)
    {
        var catalog = document.Internals.Catalog;
        var acroForm = catalog.Elements.GetDictionary("/AcroForm");

        if (acroForm is null)
        {
            acroForm = new PdfDictionary(document);
            document.Internals.AddObject(acroForm);
            catalog.Elements.SetReference("/AcroForm", acroForm);
        }

        var fields = acroForm.Elements.GetArray("/Fields");
        if (fields is null)
        {
            fields = new PdfArray(document);
            acroForm.Elements["/Fields"] = fields;
        }

        if (acroForm.Elements.GetDictionary("/DR") is null)
        {
            acroForm.Elements["/DR"] = FontResources(document, font);
            acroForm.Elements.SetString("/DA", $"{FontResourceName} 0 Tf 0 g");
        }

        // Los visores regeneran la apariencia de los campos que no la tienen.
        acroForm.Elements.SetInteger("/NeedAppearances", 1);

        return (acroForm, fields);
    }

    private static PdfArray GetOrCreateAnnots(PdfDocument document, PdfPage page)
    {
        var annots = page.Elements.GetArray("/Annots");
        if (annots is not null)
        {
            return annots;
        }

        annots = new PdfArray(document);
        page.Elements["/Annots"] = annots;
        return annots;
    }

    private static bool IsTrue(string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && (value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Trim().Equals("sí", StringComparison.OrdinalIgnoreCase)
            || value.Trim().Equals("si", StringComparison.OrdinalIgnoreCase)
            || value.Trim().Equals("x", StringComparison.OrdinalIgnoreCase)
            || value.Trim().Equals("1", StringComparison.Ordinal)
            || value.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));

    /// <summary>Escapa los caracteres especiales de una cadena de texto PDF.</summary>
    private static string EscapePdfText(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("(", "\\(", StringComparison.Ordinal)
        .Replace(")", "\\)", StringComparison.Ordinal)
        .Replace("\r", " ", StringComparison.Ordinal)
        .Replace("\n", " ", StringComparison.Ordinal);
}
