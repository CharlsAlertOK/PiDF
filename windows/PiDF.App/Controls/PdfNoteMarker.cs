namespace PiDF.App.Controls;

/// <summary>
/// Una nota del documento, para dibujarla como sobre en la página. Las coordenadas están en
/// puntos de la página con el cero arriba, igual que el resto del visor.
/// </summary>
public sealed record PdfNoteMarker(
    int PageIndex,
    int AnnotationIndex,
    double Left,
    double Top,
    double Right,
    double Bottom,
    string Text);
