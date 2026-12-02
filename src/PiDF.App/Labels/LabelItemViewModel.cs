using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PiDF.Labels;

namespace PiDF.App.Labels;

/// <summary>Una etiqueta detectada, con su miniatura y su selección.</summary>
public sealed partial class LabelItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private BitmapSource? _thumbnail;

    public LabelItemViewModel(LabelCandidate candidate, string documentName)
    {
        Candidate = candidate;
        DocumentName = documentName;
    }

    public LabelCandidate Candidate { get; }

    public string DocumentName { get; }

    public int PageNumber => Candidate.PageIndex + 1;

    public string SizeText
        => string.Create(
            CultureInfo.CurrentCulture,
            $"{Candidate.CropRect.Width:0.#} × {Candidate.CropRect.Height:0.#} pt");

    public string ConfidenceText => Candidate.Confidence.ToString("P0", CultureInfo.CurrentCulture);

    public string MethodText => Candidate.Description;

    /// <summary>Nombre de archivo sugerido al guardar esta etiqueta sola.</summary>
    public string SuggestedFileName
        => $"{Path.GetFileNameWithoutExtension(DocumentName)}-etiqueta-{PageNumber:000}";
}
