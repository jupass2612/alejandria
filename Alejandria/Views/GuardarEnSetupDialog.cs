using Alejandria.Models;
using Alejandria.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

// Antes de adjuntar: pide la carpeta Setup si falta; producto, tipo y fecha salen del PDF; aquí solo se pide el detalle y si es la firmada.
// Si el PDF no los trae (escaneo, formato viejo) se enseñan los campos para elegirlos
public static class GuardarEnSetupDialog
{
    public static async Task<DatosDocumentoSetup?> PedirAsync(XamlRoot xamlRoot, ModelRecord modelo, string archivoOrigen, string tipoDefault)
    {
        var settings = new AppSettingsService();
        settings.Load();

        if (!await CarpetaSetupHelper.PedirSiFaltaAsync(xamlRoot, settings))
        {
            return null;
        }

        var pdf = await Task.Run(() => PdfSolicitudService.Leer(archivoOrigen));
        var productos = DocumentAttachmentService.ListarProductos(settings);
        var productoDetectado = await Task.Run(() => DocumentAttachmentService.DetectarProducto(settings, modelo, pdf));
        var tipo = pdf.Tipo ?? tipoDefault;
        var fecha = pdf.FechaSolicitud ?? modelo.FechaSolicitud;

        var detalleBox = new TextBox
        {
            Header = "Detalle (opcional)",
            PlaceholderText = "Estación, motivo o revisión: XRAY4, Router, RevK"
        };

        var firmadoCheck = new CheckBox { Content = "Es la versión firmada" };

        var vistaPrevia = new TextBlock
        {
            FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };

        var origenTexto = new TextBlock
        {
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            TextWrapping = TextWrapping.Wrap
        };

        // Campos para corregir lo que se sacó del PDF; ocultos si se pudo leer todo
        var productoBox = new AutoSuggestBox
        {
            Header = "Producto (carpeta en Setup)",
            PlaceholderText = "PWS Rear, SCCM...",
            Text = productoDetectado ?? string.Empty,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var tipoCombo = new ComboBox
        {
            Header = "Tipo",
            ItemsSource = DocumentAttachmentService.Tipos.Select(DocumentAttachmentService.DescripcionTipo).ToList(),
            SelectedIndex = Math.Max(0, DocumentAttachmentService.Tipos.ToList().IndexOf(tipo)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var leyoTodo = productoDetectado is not null && pdf.Tipo is not null;
        var camposCorreccion = new StackPanel
        {
            Spacing = 12,
            Visibility = leyoTodo ? Visibility.Collapsed : Visibility.Visible,
            Children = { productoBox, tipoCombo }
        };

        var cambiarButton = new HyperlinkButton
        {
            Content = "Cambiar producto o tipo",
            Padding = new Thickness(0),
            Visibility = leyoTodo ? Visibility.Visible : Visibility.Collapsed
        };
        cambiarButton.Click += (_, _) =>
        {
            camposCorreccion.Visibility = Visibility.Visible;
            cambiarButton.Visibility = Visibility.Collapsed;
        };

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(xamlRoot),
            Title = "Guardar en Setup",
            PrimaryButtonText = "Guardar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary,
            Content = new StackPanel
            {
                Spacing = 12,
                MinWidth = 460,
                Children =
                {
                    detalleBox,
                    firmadoCheck,
                    new TextBlock { Text = "Va a quedar como", Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"] },
                    vistaPrevia,
                    origenTexto,
                    cambiarButton,
                    camposCorreccion
                }
            }
        };

        DatosDocumentoSetup Leer() => new(
            productoBox.Text?.Trim() ?? string.Empty,
            DocumentAttachmentService.Tipos[Math.Max(0, tipoCombo.SelectedIndex)],
            fecha,
            detalleBox.Text ?? string.Empty,
            firmadoCheck.IsChecked == true);

        void Refrescar()
        {
            var datos = Leer();
            var hayProducto = !string.IsNullOrWhiteSpace(datos.Producto);
            dialog.IsPrimaryButtonEnabled = hayProducto;
            vistaPrevia.Text = hayProducto
                ? $"Setup\\{DocumentAttachmentService.RutaRelativa(modelo, datos)}"
                : "Falta el producto";

            // De dónde salió cada cosa
            var notas = new List<string>
            {
                productoDetectado is null ? "No se pudo sacar el producto del PDF, elígelo abajo." : "Producto sacado del PDF.",
                pdf.Tipo is null ? $"El PDF no dice el tipo, se puso {tipoDefault}." : "Tipo sacado del título del PDF.",
                pdf.FechaSolicitud is null ? "Sin Request Date en el PDF, se usó la fecha de solicitud del modelo." : "Fecha = Request Date del PDF."
            };
            if (hayProducto && !productos.Contains(datos.Producto, StringComparer.OrdinalIgnoreCase))
            {
                notas.Add("Producto nuevo: se crea su carpeta con 01, 02 y 03.");
            }

            origenTexto.Text = string.Join(" ", notas);
        }

        productoBox.TextChanged += (s, e) =>
        {
            // Sugiere los productos que ya existen
            if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                var texto = s.Text ?? string.Empty;
                s.ItemsSource = productos.Where(p => p.Contains(texto, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            Refrescar();
        };
        productoBox.SuggestionChosen += (s, e) => s.Text = e.SelectedItem as string ?? s.Text;
        tipoCombo.SelectionChanged += (_, _) => Refrescar();
        detalleBox.TextChanged += (_, _) => Refrescar();
        firmadoCheck.Checked += (_, _) => Refrescar();
        firmadoCheck.Unchecked += (_, _) => Refrescar();

        Refrescar();

        return await dialog.ShowAsync() == ContentDialogResult.Primary ? Leer() : null;
    }
}
