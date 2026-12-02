using Microsoft.UI.Xaml;

namespace Alejandria.Services;

// Los diálogos son popups y no heredan el tema que se puso en la ventana; se les pasa el actual
public static class DialogThemeHelper
{
    public static ElementTheme Actual(XamlRoot? xamlRoot) =>
        xamlRoot?.Content is FrameworkElement raiz ? raiz.ActualTheme : ElementTheme.Default;
}
