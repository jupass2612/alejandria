using Alejandria.Models;
using Alejandria.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Alejandria.Controls;

// Fila con la ruta completa del PDF del modelo, con Copiar ruta y Abrir carpeta
public static class RutaPdfPanel
{
    public static FrameworkElement Crear(ModelRecord modelo)
    {
        var ruta = modelo.RutaDocumentoCompleta;

        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock
        {
            Text = "Ruta del PDF",
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        if (string.IsNullOrEmpty(ruta))
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Este modelo todavía no tiene PDF adjunto.",
                Style = (Style)Application.Current.Resources["BodyTextBlockStyle"],
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });
            return panel;
        }

        // Seleccionable para poder copiar a mano un pedazo
        panel.Children.Add(new TextBlock
        {
            Text = ruta,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            FontSize = 12
        });

        var copiar = new Button { Content = "Copiar ruta" };
        copiar.Click += (_, _) =>
        {
            var paquete = new DataPackage();
            paquete.SetText(ruta);
            Clipboard.SetContent(paquete);
            ToastService.Mostrar("Ruta copiada.");
        };

        var carpeta = new Button { Content = "Abrir carpeta" };
        carpeta.Click += (_, _) =>
        {
            try
            {
                var directorio = Path.GetDirectoryName(ruta);
                if (string.IsNullOrEmpty(directorio) || !Directory.Exists(directorio))
                {
                    ToastService.Mostrar("La carpeta no existe en esta PC (revisa que Setup esté sincronizado).", ToastService.Tipo.Error);
                    return;
                }

                FileOpenService.AbrirCarpeta(directorio);
            }
            catch (Exception ex)
            {
                LogService.LogError("RutaPdfPanel.AbrirCarpeta", ex);
                ToastService.Mostrar("No se pudo abrir la carpeta.", ToastService.Tipo.Error);
            }
        };

        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { copiar, carpeta }
        });

        return panel;
    }
}
