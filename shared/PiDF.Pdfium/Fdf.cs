using System.Globalization;
using System.Text;

namespace PiDF.Pdfium;

/// <summary>
/// Lectura y escritura de FDF, el formato de intercambio de datos de formulario que
/// entienden Acrobat, Foxit y la mayoría de gestores documentales. Solo se usan los
/// valores (<c>/T</c> y <c>/V</c>), que es lo que necesita un formulario relleno.
/// </summary>
public static class Fdf
{
    /// <summary>Exporta los valores de los campos a un FDF listo para guardar.</summary>
    public static byte[] Write(IEnumerable<PdfFormField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var entradas = new List<string>();

        foreach (var campo in fields)
        {
            if (!campo.CanEdit || string.IsNullOrEmpty(campo.Name) || !vistos.Add(campo.Name))
            {
                continue;
            }

            var valor = campo.Kind is PdfFormFieldKind.CheckBox or PdfFormFieldKind.RadioButton
                && EsNombrePdf(campo.Value)
                    ? "/" + campo.Value
                    : Cadena(campo.Value);

            entradas.Add($"<< /T {Cadena(campo.Name)} /V {valor} >>");
        }

        var campos = entradas.Count == 0 ? string.Empty : string.Join("\n", entradas);

        var texto = new StringBuilder();
        texto.Append("%FDF-1.2\n");
        texto.Append("1 0 obj\n");
        texto.Append("<< /FDF << /Fields [\n");
        texto.Append(campos);
        texto.Append("\n] >> >>\n");
        texto.Append("endobj\n");
        texto.Append("trailer\n<< /Root 1 0 R >>\n%%EOF\n");

        return Encoding.ASCII.GetBytes(texto.ToString());
    }

    /// <summary>Lee un FDF y devuelve los valores indexados por nombre de campo.</summary>
    public static IReadOnlyDictionary<string, string> Read(byte[] fdf)
    {
        ArgumentNullException.ThrowIfNull(fdf);

        var valores = new Dictionary<string, string>(StringComparer.Ordinal);
        var texto = Encoding.Latin1.GetString(fdf);

        var inicio = texto.IndexOf("/Fields", StringComparison.Ordinal);
        if (inicio < 0)
        {
            return valores;
        }

        var corchete = texto.IndexOf('[', inicio);
        if (corchete < 0)
        {
            return valores;
        }

        string? nombre = null;
        string? valor = null;
        var i = corchete + 1;
        var corchetes = 1;

        while (i < texto.Length)
        {
            var caracter = texto[i];

            if (caracter == '[')
            {
                corchetes++;
                i++;
                continue;
            }

            if (caracter == ']')
            {
                corchetes--;
                i++;

                if (corchetes == 0)
                {
                    break;
                }

                continue;
            }

            if (caracter == '<' && i + 1 < texto.Length && texto[i + 1] == '<')
            {
                // Empieza un campo nuevo: se cierra el anterior si estaba completo.
                if (nombre is not null && valor is not null)
                {
                    valores[nombre] = valor;
                }

                nombre = null;
                valor = null;
                i += 2;
                continue;
            }

            if (caracter == '>' && i + 1 < texto.Length && texto[i + 1] == '>')
            {
                if (nombre is not null && valor is not null)
                {
                    valores[nombre] = valor;
                }

                nombre = null;
                valor = null;
                i += 2;
                continue;
            }

            if (caracter == '/' && i + 1 < texto.Length)
            {
                var clave = LeerNombre(texto, ref i);
                if (clave is "T" or "V")
                {
                    var contenido = LeerValor(texto, ref i);
                    if (clave == "T")
                    {
                        nombre = contenido;
                    }
                    else
                    {
                        valor = contenido;
                    }
                }

                continue;
            }

            i++;
        }

        if (nombre is not null && valor is not null)
        {
            valores[nombre] = valor;
        }

        return valores;
    }

    /// <summary>Nombre PDF en texto plano, sin la barra y con los escapes resueltos.</summary>
    private static string LeerNombre(string texto, ref int i)
    {
        i++; // salta la barra
        var nombre = new StringBuilder();

        while (i < texto.Length)
        {
            var caracter = texto[i];
            if (caracter is ' ' or '\r' or '\n' or '\t' or '/' or '[' or ']' or '<' or '>' or '(' or ')')
            {
                break;
            }

            if (caracter == '#'
                && i + 2 < texto.Length
                && int.TryParse(texto.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codigo))
            {
                nombre.Append((char)codigo);
                i += 3;
                continue;
            }

            nombre.Append(caracter);
            i++;
        }

        return nombre.ToString();
    }

    /// <summary>Lee el valor que sigue a una clave: literal, cadena hexadecimal o nombre.</summary>
    private static string LeerValor(string texto, ref int i)
    {
        while (i < texto.Length && char.IsWhiteSpace(texto[i]))
        {
            i++;
        }

        if (i >= texto.Length)
        {
            return string.Empty;
        }

        return texto[i] switch
        {
            '(' => LeerLiteral(texto, ref i),
            '<' => LeerHexadecimal(texto, ref i),
            '/' => LeerNombre(texto, ref i),
            _ => LeerToken(texto, ref i),
        };
    }

    private static string LeerLiteral(string texto, ref int i)
    {
        i++; // salta el paréntesis de apertura
        var bytes = new List<byte>();
        var profundidad = 1;

        while (i < texto.Length)
        {
            var caracter = texto[i];

            if (caracter == '\\' && i + 1 < texto.Length)
            {
                var siguiente = texto[i + 1];
                switch (siguiente)
                {
                    case 'n': bytes.Add((byte)'\n'); i += 2; continue;
                    case 'r': bytes.Add((byte)'\r'); i += 2; continue;
                    case 't': bytes.Add((byte)'\t'); i += 2; continue;
                    case 'b': bytes.Add((byte)'\b'); i += 2; continue;
                    case 'f': bytes.Add((byte)'\f'); i += 2; continue;
                    case '(':
                    case ')':
                    case '\\':
                        bytes.Add((byte)siguiente);
                        i += 2;
                        continue;
                    default:
                        if (siguiente is >= '0' and <= '7')
                        {
                            var octal = 0;
                            var digitos = 0;
                            i++;
                            while (i < texto.Length && digitos < 3 && texto[i] is >= '0' and <= '7')
                            {
                                octal = (octal * 8) + (texto[i] - '0');
                                i++;
                                digitos++;
                            }

                            bytes.Add((byte)(octal & 0xFF));
                            continue;
                        }

                        bytes.Add((byte)siguiente);
                        i += 2;
                        continue;
                }
            }

            if (caracter == '(')
            {
                profundidad++;
            }
            else if (caracter == ')')
            {
                profundidad--;
                if (profundidad == 0)
                {
                    i++;
                    break;
                }
            }

            bytes.Add((byte)caracter);
            i++;
        }

        return Decodificar(bytes.ToArray());
    }

    private static string LeerHexadecimal(string texto, ref int i)
    {
        i++; // salta '<'
        var digitos = new StringBuilder();

        while (i < texto.Length && texto[i] != '>')
        {
            if (Uri.IsHexDigit(texto[i]))
            {
                digitos.Append(texto[i]);
            }

            i++;
        }

        if (i < texto.Length)
        {
            i++;
        }

        if (digitos.Length % 2 == 1)
        {
            digitos.Append('0');
        }

        var bytes = new byte[digitos.Length / 2];
        for (var posicion = 0; posicion < bytes.Length; posicion++)
        {
            bytes[posicion] = byte.Parse(
                digitos.ToString(posicion * 2, 2),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture);
        }

        return Decodificar(bytes);
    }

    private static string LeerToken(string texto, ref int i)
    {
        var inicio = i;
        while (i < texto.Length && !char.IsWhiteSpace(texto[i]) && texto[i] is not ('/' or '[' or ']' or '<' or '>' or '(' or ')'))
        {
            i++;
        }

        return texto[inicio..i];
    }

    /// <summary>
    /// Texto de un valor PDF: si empieza por la marca UTF-16 (<c>FE FF</c>) se lee como
    /// UTF-16BE, que es lo que escribe Acrobat con acentos; si no, es texto de un byte.
    /// </summary>
    private static string Decodificar(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        return Encoding.Latin1.GetString(bytes);
    }

    /// <summary>Cadena PDF: literal si es ASCII y hexadecimal UTF-16 si tiene acentos.</summary>
    private static string Cadena(string valor)
    {
        if (valor.Length == 0)
        {
            return "()";
        }

        var ascii = true;
        foreach (var caracter in valor)
        {
            if (caracter < 0x20 || caracter > 0x7E)
            {
                ascii = false;
                break;
            }
        }

        if (!ascii)
        {
            var bytes = Encoding.BigEndianUnicode.GetBytes(valor);
            var hex = new StringBuilder("<FEFF", 8 + (bytes.Length * 2));
            foreach (var octeto in bytes)
            {
                hex.Append(octeto.ToString("X2", CultureInfo.InvariantCulture));
            }

            hex.Append('>');
            return hex.ToString();
        }

        var literal = new StringBuilder(valor.Length + 2);
        literal.Append('(');
        foreach (var caracter in valor)
        {
            if (caracter is '(' or ')' or '\\')
            {
                literal.Append('\\');
            }

            literal.Append(caracter);
        }

        literal.Append(')');
        return literal.ToString();
    }

    /// <summary>Si el valor sirve como nombre PDF (por ejemplo <c>Yes</c> de una casilla).</summary>
    private static bool EsNombrePdf(string valor)
    {
        if (string.IsNullOrEmpty(valor))
        {
            return false;
        }

        foreach (var caracter in valor)
        {
            if (!char.IsAsciiLetterOrDigit(caracter) && caracter is not ('_' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }
}
