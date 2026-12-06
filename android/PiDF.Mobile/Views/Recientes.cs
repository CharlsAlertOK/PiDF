using System.Text.Json;
using PiDF.Core.Imaging;
using PiDF.Pdfium;

namespace PiDF.Mobile.Views;

/// <summary>Un PDF abierto hace poco, con su miniatura y su copia para poder reabrirlo.</summary>
internal sealed class Reciente
{
    public string Id { get; set; } = string.Empty;

    public string Nombre { get; set; } = string.Empty;

    public string Ruta { get; set; } = string.Empty;

    public string? Miniatura { get; set; }

    public int Paginas { get; set; }

    public DateTimeOffset Abierto { get; set; }

    public string Detalle => Paginas switch
    {
        0 => Abierto.ToLocalTime().ToString("g"),
        1 => $"1 página · {Abierto.ToLocalTime():g}",
        _ => $"{Paginas} páginas · {Abierto.ToLocalTime():g}",
    };
}

/// <summary>
/// Historial de los últimos PDF abiertos. Se guarda una copia de cada uno en la
/// carpeta privada de la app, así se puede reabrir aunque el original se mueva.
/// </summary>
internal static class Recientes
{
    private const string Clave = "pidf.recientes";
    private const int Maximo = 12;

    private static string Carpeta => Path.Combine(FileSystem.AppDataDirectory, "recientes");

    public static IReadOnlyList<Reciente> Leer()
    {
        try
        {
            var texto = Preferences.Default.Get(Clave, string.Empty);
            if (string.IsNullOrWhiteSpace(texto))
            {
                return [];
            }

            var lista = JsonSerializer.Deserialize<List<Reciente>>(texto) ?? [];
            return lista.Where(entrada => File.Exists(entrada.Ruta)).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Guarda una copia del PDF, su miniatura y lo pone el primero de la lista.</summary>
    public static async Task<Reciente> GuardarAsync(string nombre, byte[] contenido)
    {
        Directory.CreateDirectory(Carpeta);

        var id = Guid.NewGuid().ToString("n");
        var ruta = Path.Combine(Carpeta, $"{id}.pdf");
        await File.WriteAllBytesAsync(ruta, contenido);

        var (paginas, miniatura) = await Task.Run(() => Describir(id, contenido));

        var entrada = new Reciente
        {
            Id = id,
            Nombre = string.IsNullOrWhiteSpace(nombre) ? "documento.pdf" : nombre,
            Ruta = ruta,
            Miniatura = miniatura,
            Paginas = paginas,
            Abierto = DateTimeOffset.Now,
        };

        var lista = Leer().ToList();
        lista.Insert(0, entrada);

        while (lista.Count > Maximo)
        {
            var sobrante = lista[^1];
            lista.RemoveAt(lista.Count - 1);
            BorrarArchivos(sobrante);
        }

        Preferences.Default.Set(Clave, JsonSerializer.Serialize(lista));
        return entrada;
    }

    public static void Borrar(Reciente entrada)
    {
        var lista = Leer().Where(otra => otra.Id != entrada.Id).ToList();
        Preferences.Default.Set(Clave, JsonSerializer.Serialize(lista));
        BorrarArchivos(entrada);
    }

    private static (int Paginas, string? Miniatura) Describir(string id, byte[] contenido)
    {
        try
        {
            using var documento = PdfiumDocument.Load(contenido);
            var paginas = documento.PageCount;

            if (paginas == 0)
            {
                return (0, null);
            }

            using var pagina = documento.LoadPage(0);

            const int ancho = 120;
            var alto = Math.Max(1, (int)Math.Round(ancho * pagina.Height / Math.Max(1, pagina.Width)));

            var buffer = new byte[ancho * alto * 4];
            pagina.RenderPage(buffer, ancho, alto, ancho * 4);

            var miniatura = Path.Combine(Carpeta, $"{id}.png");
            using (var archivo = File.Create(miniatura))
            {
                PngWriter.WriteFromBgra(archivo, buffer, ancho, alto, ancho * 4);
            }

            return (paginas, miniatura);
        }
        catch (Exception)
        {
            // Un PDF raro no debe impedir abrirlo: se guarda sin miniatura.
            return (0, null);
        }
    }

    private static void BorrarArchivos(Reciente entrada)
    {
        foreach (var ruta in new[] { entrada.Ruta, entrada.Miniatura })
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(ruta) && File.Exists(ruta))
                {
                    File.Delete(ruta);
                }
            }
            catch (Exception)
            {
                // Si no se puede borrar, no es grave: queda como archivo suelto.
            }
        }
    }
}
