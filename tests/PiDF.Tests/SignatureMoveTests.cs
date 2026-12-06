using PiDF.Annotations;
using PiDF.Pdf;
using PiDF.Pdfium;
using PiDF.Tests.Infrastructure;

namespace PiDF.Tests;

/// <summary>
/// Al mover una firma tiene que moverse la firma entera: el marco y lo que se ve dentro.
/// Antes solo se movía el rectángulo y lo escrito se quedaba donde estaba.
/// </summary>
[Collection("PDFium")]
public sealed class SignatureMoveTests
{
    private const int Ancho = 612;
    private const int Alto = 792;

    [Fact]
    public void AStampedTextSignatureMovesWithItsFrame()
    {
        byte[] conFirma;
        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(Ancho, Alto)))
        {
            // Igual que "Firmar" con sello: texto centrado en la página.
            AnnotationBridge.Apply(
                documento,
                [
                    new Annotation
                    {
                        Page = 0,
                        Kind = AnnotationKind.FreeText,
                        Rect = new AnnotationRect(150, 373, 462, 419),
                        Contents = "Firmado por Alguien",
                        Color = "#111111",
                        Author = "prueba",
                    },
                ]);

            conFirma = documento.SaveBytes();
        }

        var antes = CentroDeLaTinta(conFirma);
        Assert.NotNull(antes);

        // Se arrastra 100 pt hacia arriba en la pantalla: en el PDF son +100 en Y.
        var centroY = Alto - ((373 + 419) / 2.0);
        var movido = PdfStamping.MoveHit(conFirma, 0, 306, centroY, 0, -100);
        var despues = CentroDeLaTinta(movido);

        Assert.NotNull(despues);
        Assert.InRange(despues.Value.X, antes.Value.X - 3, antes.Value.X + 3);
        Assert.InRange(despues.Value.Y, antes.Value.Y - 103, antes.Value.Y - 97);
    }

    [Fact]
    public void AHandwrittenSignatureMovesWithItsStrokes()
    {
        // Un trazo corto y horizontal dentro de la firma.
        var puntos = Enumerable.Range(0, 20)
            .Select(i => new AnnotationPoint(200 + (i * 5), 400 + (i % 5)))
            .ToArray();

        byte[] conFirma;
        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(Ancho, Alto)))
        {
            AnnotationBridge.Apply(
                documento,
                [
                    new Annotation
                    {
                        Page = 0,
                        Kind = AnnotationKind.Ink,
                        Rect = new AnnotationRect(200, 400, 295, 406),
                        Points = puntos,
                        Color = "#111111",
                        Author = "prueba",
                    },
                ]);

            conFirma = documento.SaveBytes();
        }

        var antes = CentroDeLaTinta(conFirma);
        Assert.NotNull(antes);

        var movido = PdfStamping.MoveHit(conFirma, 0, 247, Alto - 403, 60, 0);
        var despues = CentroDeLaTinta(movido);

        Assert.NotNull(despues);
        Assert.InRange(despues.Value.X, antes.Value.X + 57, antes.Value.X + 63);
        Assert.InRange(despues.Value.Y, antes.Value.Y - 3, antes.Value.Y + 3);
    }

    [Fact]
    public void AThickerPenLeavesMoreInk()
    {
        // El mismo trazo con pluma normal y con pluma gruesa.
        var fino = PixelesDeTinta(1);
        var grueso = PixelesDeTinta(8);

        Assert.True(fino > 0, "la pluma normal no dibujó nada");
        Assert.True(grueso > fino * 2, $"la pluma gruesa dibujó {grueso} px y la normal {fino} px");
    }

    private static int PixelesDeTinta(double grosor)
    {
        var puntos = Enumerable.Range(0, 40)
            .Select(i => new AnnotationPoint(200 + (i * 4), 400))
            .ToArray();

        byte[] pdf;
        using (var documento = PdfiumDocument.Load(MinimalPdfFactory.BlankPage(Ancho, Alto)))
        {
            AnnotationBridge.Apply(
                documento,
                [
                    new Annotation
                    {
                        Page = 0,
                        Kind = AnnotationKind.Ink,
                        Rect = new AnnotationRect(200, 398, 360, 402),
                        Points = puntos,
                        Color = "#111111",
                        Author = "prueba",
                    },
                ],
                grosor);

            pdf = documento.SaveBytes();
        }

        using var cargado = PdfiumDocument.Load(pdf);
        using var pagina = cargado.LoadPage(0);

        var mapa = new byte[Ancho * Alto * 4];
        pagina.RenderPage(mapa, Ancho, Alto, Ancho * 4);

        var cuenta = 0;
        for (var y = 0; y < Alto; y++)
        {
            for (var x = 0; x < Ancho; x++)
            {
                var i = ((y * Ancho) + x) * 4;
                if ((mapa[i] + mapa[i + 1] + mapa[i + 2]) / 3 < 200)
                {
                    cuenta++;
                }
            }
        }

        return cuenta;
    }

    /// <summary>Centro de los píxeles oscuros de la página, en puntos con el eje Y hacia abajo.</summary>
    private static (double X, double Y)? CentroDeLaTinta(byte[] pdf)
    {
        using var documento = PdfiumDocument.Load(pdf);
        using var pagina = documento.LoadPage(0);

        var ancho = (int)Math.Round(pagina.Width);
        var alto = (int)Math.Round(pagina.Height);
        var mapa = new byte[ancho * alto * 4];
        pagina.RenderPage(mapa, ancho, alto, ancho * 4);

        double sumaX = 0, sumaY = 0;
        var cuenta = 0;

        for (var y = 0; y < alto; y++)
        {
            for (var x = 0; x < ancho; x++)
            {
                var i = ((y * ancho) + x) * 4;
                var gris = (mapa[i] + mapa[i + 1] + mapa[i + 2]) / 3;
                if (gris >= 100)
                {
                    continue;
                }

                sumaX += x;
                sumaY += y;
                cuenta++;
            }
        }

        return cuenta == 0 ? null : (sumaX / cuenta, sumaY / cuenta);
    }
}
