using Alejandria.Services;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Alejandria.Converters;

// Estatus a fondo tenue de la píldora (el color del estatus con poca opacidad)
public sealed class StatusToTintBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var status = value as string ?? string.Empty;
        var (r, g, b) = StatusColorHelper.GetRgb(status);
        return new SolidColorBrush(Color.FromArgb(48, r, g, b));
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotSupportedException();
}
