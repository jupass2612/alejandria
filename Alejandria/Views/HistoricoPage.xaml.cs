using Alejandria.Models;
using Alejandria.Services;
using Alejandria.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Alejandria.Views;

public sealed partial class HistoricoPage : Page
{
    public HistoricoViewModel ViewModel { get; } = new();

    public HistoricoPage()
    {
        InitializeComponent();
        Loaded += HistoricoPage_Loaded;
    }

    private async void HistoricoPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ViewModel.FiltroTexto = SearchBox.Text;
    }

    private void AreaTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string area })
        {
            ViewModel.FiltroArea = area;
        }
    }

    private async void VerDetallesButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ModelRecord modelo })
        {
            return;
        }

        try
        {
            var detalles = await ViewModel.ObtenerDetallesAsync(modelo);

            var dialog = new VerDetallesDialog(modelo, detalles)
            {
                XamlRoot = XamlRoot,
                RequestedTheme = DialogThemeHelper.Actual(XamlRoot)
            };

            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            // Que un error al armar el diálogo no tire la app
            LogService.LogError("HistoricoPage.VerDetalles", ex);
            ToastService.Mostrar("No se pudo abrir Ver detalles. Revisa el registro de errores.", ToastService.Tipo.Error);
        }
    }

    private async void ActualizarButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ModelRecord original })
        {
            return;
        }

        var dialog = new UpdateModelDialog(original)
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot)
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary || dialog.Result is not { } nuevo)
        {
            return;
        }

        var creado = await ViewModel.CrearActualizacionAsync(original, nuevo, dialog.AreasCambiadas);
        if (creado is null)
        {
            return;
        }

        await PedirJustificacionAsync(creado);

        // El modelo nuevo va directo a configurarse
        Frame.Navigate(typeof(ModelConfigPage), creado);
    }

    private async void AdjuntarPdfCorregidoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ModelRecord modelo })
        {
            return;
        }

        var archivoOrigen = await FilePickerHelper.PickOpenFileAsync(".pdf");
        if (archivoOrigen is null)
        {
            return;
        }

        var datos = await GuardarEnSetupDialog.PedirAsync(XamlRoot, modelo, archivoOrigen, DocumentAttachmentService.TipoNuevoModelo);
        if (datos is null)
        {
            return;
        }

        var ok = await ViewModel.AdjuntarPdfCorregidoAsync(modelo, archivoOrigen, datos);
        if (!ok)
        {
            var errorDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
                Title = "No se pudo adjuntar",
                Content = ViewModel.ErrorMessage ?? "No se pudo guardar el PDF corregido.",
                CloseButtonText = "Entendido"
            };
            await errorDialog.ShowAsync();
            return;
        }

        var confirmacion = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "PDF actualizado",
            Content = $"Se guardó el PDF corregido para \"{modelo.NumeroModelo} — {modelo.NombreModelo}\". El Estado del Documento ya se regresó a Correcto.",
            CloseButtonText = "Entendido"
        };
        await confirmacion.ShowAsync();

        await ViewModel.InitializeAsync();
    }

    // Pide el PDF del cambio (opcional)
    private async Task PedirJustificacionAsync(ModelRecord nuevo)
    {
        var pedirDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "Justificación del cambio",
            Content = $"Se creó \"{nuevo.NumeroModelo} — {nuevo.NombreModelo}\". Antes de configurarlo, adjunta el PDF que justifica este cambio de número de parte (por ejemplo, el ECN o la notificación del cambio) — se guarda igual que en Altas de Modelos.",
            PrimaryButtonText = "Adjuntar PDF",
            CloseButtonText = "Omitir por ahora",
            DefaultButton = ContentDialogButton.Primary
        };

        if (await pedirDialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var archivoOrigen = await FilePickerHelper.PickOpenFileAsync(".pdf");
        if (archivoOrigen is null)
        {
            return;
        }

        // Es un cambio de número de parte: MCR
        var datos = await GuardarEnSetupDialog.PedirAsync(XamlRoot, nuevo, archivoOrigen, DocumentAttachmentService.TipoCambioModelo);
        if (datos is null)
        {
            return;
        }

        var ok = await ViewModel.AdjuntarJustificacionAsync(nuevo, archivoOrigen, datos);
        if (!ok)
        {
            var errorDialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
                Title = "No se pudo adjuntar",
                Content = "El modelo se creó de todas formas. Puedes intentar adjuntar el PDF de justificación después, desde \"Altas de Modelos\".",
                CloseButtonText = "Entendido"
            };
            await errorDialog.ShowAsync();
        }
    }

    private void BuscarAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        SearchBox.Focus(FocusState.Keyboard);
    }
}
