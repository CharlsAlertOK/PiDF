using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Resaltar y subrayar se aplican al texto seleccionado, que ocupa varias líneas: hay que
/// pintar una marca por cada línea, en una sola pasada.
/// </summary>
[Collection("PDFium")]
public sealed class TextMarkTests
{
    private const int Ancho = 612;
    private const int Alto = 792;

    [Fact]
    public void ResaltarDosLineasPintaElDobleQueUna()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        var una = PixelesPintados(PdfStamping.MarkMany(
            pdf, 0, [(100, 100, 300, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0));

        var dos = PixelesPintados(PdfStamping.MarkMany(
            pdf,
            0,
            [(100, 100, 300, 116), (100, 130, 300, 146)],
            PdfStamping.PageMark.Highlight,
            255,
            212,
            0));

        Assert.True(una > 0, "la primera línea no se resaltó");
        Assert.True(dos > una * 1.8, $"dos líneas pintaron {dos} px y una sola {una} px");
    }

    [Fact]
    public void SubrayarDosLineasDejaDosLineasYNoUnBloque()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        var subrayado = PdfStamping.MarkMany(
            pdf,
            0,
            [(100, 100, 300, 116), (100, 130, 300, 146)],
            PdfStamping.PageMark.Underline,
            229,
            57,
            53,
            2);

        using var documento = PdfiumDocument.Load(subrayado);
        using var pagina = documento.LoadPage(0);

        // El subrayado no rellena: se queda en dos franjas finas, no en un bloque.
        Assert.True(ContarTinta(subrayado) < 300 * 46 / 2);
        Assert.True(PdfPageContent.CountObjects(pagina) >= 2);
    }

    [Fact]
    public void MarcarSinZonasNoTocaElDocumento()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);
        var resultado = PdfStamping.MarkMany(pdf, 0, [], PdfStamping.PageMark.Highlight, 255, 212, 0);

        Assert.Same(pdf, resultado);
    }

    [Fact]
    public void MarcarDosVecesLaMismaZonaNoApilaCapas()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);
        (double, double, double, double) zona = (100, 100, 300, 116);

        var unaVez = PdfStamping.MarkMany(pdf, 0, [zona], PdfStamping.PageMark.Highlight, 255, 212, 0);
        var dosVeces = PdfStamping.MarkMany(unaVez, 0, [zona], PdfStamping.PageMark.Highlight, 255, 212, 0);

        // La segunda pasada quita la anterior: no se acumulan capas que tapen el texto.
        var tintaUna = PixelesPintados(unaVez);
        var tintaDos = PixelesPintados(dosVeces);

        Assert.InRange(tintaDos, tintaUna * 0.95, tintaUna * 1.05);
    }

    [Fact]
    public void SubrayarLaMismaZonaDosVecesNoEngordaLaRaya()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);
        (double, double, double, double) zona = (100, 100, 300, 116);

        var unaVez = PdfStamping.MarkMany(pdf, 0, [zona], PdfStamping.PageMark.Underline, 229, 57, 53, 2);
        var dosVeces = PdfStamping.MarkMany(unaVez, 0, [zona], PdfStamping.PageMark.Underline, 229, 57, 53, 2);

        var tintaUna = PixelesPintados(unaVez);
        var tintaDos = PixelesPintados(dosVeces);

        Assert.InRange(tintaDos, tintaUna * 0.9, tintaUna * 1.1);
    }

    [Fact]
    public void LasDosMitadesDeUnRenglonSeSubrayanALaMismaAltura()
    {
        using var documento = PdfiumDocument.Load(MinimalPdfFactory.TextDocument("Una linea de prueba para subrayar"));
        using var pagina = documento.LoadPage(0);
        using var texto = pagina.OpenText();
        var layout = texto.CreateLayout();

        Assert.True(layout.Text.Length > 10);

        var mitad = layout.Text.Length / 2;
        var primera = layout.RectanglesByLine(0, mitad);
        var segunda = layout.RectanglesByLine(mitad, layout.Text.Length - mitad);

        Assert.NotEmpty(primera);
        Assert.NotEmpty(segunda);

        // La raya se pinta en el borde inferior: los dos trozos deben coincidir.
        Assert.Equal(primera[0].Bottom, segunda[0].Bottom, 1);
    }

    [Fact]
    public void LaNotaSePuedeCambiarDespuesDeCreada()
    {
        byte[] conNota;

        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(Ancho, Alto)))
        {
            using var pagina = documento.LoadPage(0);
            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec("Text", 100, 600, 126, 626, 255, 212, 0, Contents: "primera")));
            conNota = documento.SaveBytes();
        }

        using (var documento = PdfiumDocument.Load(conNota))
        {
            using var pagina = documento.LoadPage(0);
            Assert.True(pagina.UpdateAnnotationText(0, "segunda"));
            conNota = documento.SaveBytes();
        }

        using var final = PdfiumDocument.Load(conNota);
        using var hoja = final.LoadPage(0);
        var nota = Assert.Single(hoja.ReadAnnotations());
        Assert.Equal("segunda", nota.Contents);
    }

    [Fact]
    public void ResaltarUnaPalabraDentroDeUnaFraseResaltadaNoBorraLaFrase()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        // Primero se resalta una frase entera.
        var frase = PdfStamping.MarkMany(
            pdf, 0, [(100, 100, 400, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0);

        var tintaFrase = PixelesPintados(frase);

        // Después se resalta una palabra dentro de ella.
        var conPalabra = PdfStamping.MarkMany(
            frase, 0, [(150, 100, 250, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0);

        var tintaFinal = PixelesPintados(conPalabra);

        // La frase sigue resaltada: la tinta no baja (solo puede subir un poco).
        Assert.True(
            tintaFinal >= tintaFrase * 0.98,
            $"la frase tenía {tintaFrase} px y después de resaltar una palabra queda con {tintaFinal} px");

        // Y no se apila: el doble de capa en la palabra se habría notado mucho.
        Assert.True(
            tintaFinal <= tintaFrase * 1.15,
            $"se apilaron capas: de {tintaFrase} px a {tintaFinal} px");
    }

    [Fact]
    public void ResaltarLoMismoDosVecesNoQuitaNiApila()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);
        (double, double, double, double) zona = (100, 100, 300, 116);

        var unaVez = PdfStamping.MarkMany(pdf, 0, [zona], PdfStamping.PageMark.Highlight, 255, 212, 0);
        var dosVeces = PdfStamping.MarkMany(unaVez, 0, [zona], PdfStamping.PageMark.Highlight, 255, 212, 0);

        var tintaUna = PixelesPintados(unaVez);
        var tintaDos = PixelesPintados(dosVeces);

        Assert.InRange(tintaDos, tintaUna * 0.95, tintaUna * 1.05);
    }

    [Fact]
    public void UnaNotaCreadaApareceEnLaListaDeNotas()
    {
        byte[] pdf;

        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(Ancho, Alto)))
        {
            using var pagina = documento.LoadPage(0);
            Assert.True(pagina.AddAnnotation(new PdfAnnotSpec("Text", 100, 600, 126, 626, 255, 212, 0)));
            pdf = documento.SaveBytes();
        }

        var notas = PdfStamping.ListNotes(pdf);

        var nota = Assert.Single(notas);
        Assert.Equal(0, nota.PageIndex);
        Assert.Equal(0, nota.Index);
        Assert.InRange(nota.Left, 99, 101);
        Assert.InRange(nota.Bottom, 599, 601);
    }

    [Fact]
    public void LaFlechaSeDibujaEnLaPagina()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        // De (100, 400) a (300, 400) en coordenadas PDF.
        var conFlecha = PdfStamping.Arrow(pdf, 0, 100, 400, 300, 400, 17, 17, 17, 2);

        var tinta = ContarTinta(conFlecha);
        Assert.True(tinta > 200, $"la flecha solo pintó {tinta} px");

        // La punta añade tinta por encima de una línea lisa.
        using var documento = PdfiumDocument.Load(pdf);
        using var pagina = documento.LoadPage(0);
        PdfPageContent.StrokeLine(pagina, 100, 400, 300, 400, 17, 17, 17, 2);
        var soloLinea = ContarTinta(documento.SaveBytes());

        Assert.True(tinta > soloLinea, $"flecha {tinta} px, línea sola {soloLinea} px");
    }

    [Fact]
    public void RecortarLaPaginaCambiaSuTamanoYDesplazaElContenido()
    {
        // Página de 200x100 con un cuadrado azul de (20,20) a (80,60).
        var pdf = MinimalPdfFactory.SolidPage(200, 100);

        // Se recorta de (10,10) a (110,80): la hoja debe quedar de 100x70.
        var recortado = PdfPageOperations.CropPage(pdf, 0, 10, 10, 110, 80);

        using var documento = PdfiumDocument.Load(recortado);
        using var pagina = documento.LoadPage(0);

        Assert.InRange(pagina.Width, 99, 101);
        Assert.InRange(pagina.Height, 69, 71);

        // El cuadrado estaba a 10 pt del borde elegido: ahora debe empezar en (10,10).
        var caja = PdfPageContent.GetObjectBounds(pagina, 0);
        Assert.NotNull(caja);
        Assert.InRange(caja.Value.Left, 9, 11);
        Assert.InRange(caja.Value.Bottom, 9, 11);
    }

    [Fact]
    public void DosResaltadosQueSeSolapanParcialmenteNoOscurecenElTrozoComun()
    {
        var pdf = MinimalPdfFactory.BlankPage(Ancho, Alto);

        // Primero una frase; después otra que la pisa a medias (el caso que antes apilaba
        // capas: el trozo común salía amarillo plano, sin transparencia).
        var conFrase = PdfStamping.MarkMany(
            pdf, 0, [(100, 100, 400, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0);

        var conDos = PdfStamping.MarkMany(
            conFrase, 0, [(300, 100, 500, 116)], PdfStamping.PageMark.Highlight, 255, 212, 0);

        using var documento = PdfiumDocument.Load(conDos);
        using var pagina = documento.LoadPage(0);

        var mapa = new byte[Ancho * Alto * 4];
        pagina.RenderPage(mapa, Ancho, Alto, Ancho * 4);

        // Un punto de la primera zona que no pisa la segunda (x=200) y otro del solape (x=350).
        var soloPrimera = ColorEn(mapa, 200, 108);
        var solape = ColorEn(mapa, 350, 108);
        var soloSegunda = ColorEn(mapa, 450, 108);

        Assert.Equal(soloPrimera, solape);
        Assert.Equal(soloSegunda, solape);

        // Y sigue habiendo transparencia: el amarillo no llega a ser plano.
        Assert.True(solape.B > 60, $"el solape quedó sin transparencia: {solape}");
    }

    private static (byte R, byte G, byte B) ColorEn(byte[] mapa, int x, int y)
    {
        var i = ((y * Ancho) + x) * 4;
        return (mapa[i + 2], mapa[i + 1], mapa[i]);
    }

    [Fact]
    public void LasMarcasCaenSobreElTextoAunqueLaCajaDeRecorteEsteDesplazada()
    {
        var pdf = MinimalPdfFactory.OffsetCropBoxPage();

        using var documento = PdfiumDocument.Load(pdf);
        using var pagina = documento.LoadPage(0);
        var layout = documento.GetTextLayout(0);

        Assert.True(layout.Count > 3, "no se extrajo el texto de la página");

        var caja = layout.BoxAt(0);
        var (izquierda, abajo) = pagina.ViewToPdf(caja.Left, caja.Bottom);
        var (_, arriba) = pagina.ViewToPdf(caja.Left, caja.Top);

        // El texto se dibujó en (72, 700) en coordenadas PDF: la vuelta tiene que devolver
        // ese mismo sitio. Restando la altura saldría unas 25 líneas más abajo.
        Assert.InRange(izquierda, 70, 74);
        Assert.InRange(abajo, 694, 703);
        Assert.InRange(arriba, abajo + 5, abajo + 22);
    }

    [Fact]
    public void LoPintadoEnUnaCajaDeRecorteDesplazadaQuedaDentroDeLaPagina()
    {
        var pdf = MinimalPdfFactory.OffsetCropBoxPage();

        using var documento = PdfiumDocument.Load(pdf);
        var layout = documento.GetTextLayout(0);
        var caja = layout.BoxAt(0);

        var marcado = PdfStamping.MarkMany(
            pdf,
            0,
            [(caja.Left, caja.Top, caja.Right, caja.Bottom)],
            PdfStamping.PageMark.Highlight,
            255,
            212,
            0);

        using var revisado = PdfiumDocument.Load(marcado);
        using var pagina = revisado.LoadPage(0);

        var marcas = PdfPageContent.FindMarksInArea(
            pagina, caja.Left - 2, 690, caja.Right + 2, 715, 255, 212, 0, minimo: 0);

        Assert.NotEmpty(marcas);
    }

    private static int PixelesPintados(byte[] pdf)
        => ContarTinta(pdf);

    private static int ContarTinta(byte[] pdf)
    {
        using var documento = PdfiumDocument.Load(pdf);
        using var pagina = documento.LoadPage(0);

        var mapa = new byte[Ancho * Alto * 4];
        pagina.RenderPage(mapa, Ancho, Alto, Ancho * 4);

        var cuenta = 0;
        for (var y = 0; y < Alto; y++)
        {
            for (var x = 0; x < Ancho; x++)
            {
                var i = ((y * Ancho) + x) * 4;
                if ((mapa[i] + mapa[i + 1] + mapa[i + 2]) / 3 < 250)
                {
                    cuenta++;
                }
            }
        }

        return cuenta;
    }
}
