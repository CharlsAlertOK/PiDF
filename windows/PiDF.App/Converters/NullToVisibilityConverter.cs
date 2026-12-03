using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace PiDF.App.Converters;

/// <summary>Muestra el elemento cuando el valor es <c>null</c> (estado vacío).</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
