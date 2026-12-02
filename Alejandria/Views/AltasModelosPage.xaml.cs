using System.Linq;
using Alejandria.Models;
using Alejandria.Services;
using Alejandria.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

public sealed partial class AltasModelosPage : Page
{
    public AltasModelosViewModel ViewModel { get; } = new();

    public AltasModelosPage()
    {
        InitializeComponent();
        Loaded += AltasModelosPage_Loaded;
    }

    // Ctrl+N puede llegar antes de que cargue la página
    private bool _abrirAñadirAlCargar;
    private bool _cargada;

    private async void AltasModelosPage_Loaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.InitializeAsync();
        _cargada = true;

        if (_abrirAñadirAlCargar)
        {
            _abrirAñadirAlCargar = false;
            await AbrirAñadirModeloAsync();
        }
    }

    // Pestañas de área
    private void AreaTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string area })
        {
            ViewModel.FiltroArea = area;
        }
    }

    private void ConfigurarButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ModelRecord modelo })
        {
            Frame.Navigate(typeof(ModelConfigPage), modelo);
        }
    }

    private async void AddModelButton_Click(object sender, RoutedEventArgs e) => await AbrirAñadirModeloAsync();

    public async Task AbrirAñadirModeloAsync()
    {
        if (!_cargada)
        {
            _abrirAñadirAlCargar = true;
            return;
        }

        var dialog = new AddModelDialog(ViewModel.Records.ToList())
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot)
        };

        try
        {
            await dialog.ShowAsync();
        }
        catch (Exception)
        {
            // Ya había otro diálogo abierto
            return;
        }

        if (dialog.Result is { } newRecord)
        {
            await ViewModel.AddModelAsync(newRecord);
            if (!ViewModel.HasError)
            {
                ToastService.Mostrar($"Modelo \"{newRecord.NombreModelo}\" registrado.");
            }
        }
    }

    private async void EditModelButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModelRecord existing })
        {
            return;
        }

        var dialog = new AddModelDialog(existing, ViewModel.Records.ToList())
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot)
        };

        await dialog.ShowAsync();
        if (dialog.Result is { } updatedRecord)
        {
            await ViewModel.UpdateModelAsync(updatedRecord);
            if (!ViewModel.HasError)
            {
                ToastService.Mostrar("Cambios guardados.");
            }
        }
    }

    private async void DocumentoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModelRecord record })
        {
            return;
        }

        if (record.TieneDocumentoAdjunto)
        {
            ViewModel.AbrirDocumento(record);
            return;
        }

        await AdjuntarDesdeArchivoAsync(record);
    }

    private async void ReemplazarDocumentoButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModelRecord record })
        {
            return;
        }

        await AdjuntarDesdeArchivoAsync(record);
    }

    private async Task AdjuntarDesdeArchivoAsync(ModelRecord record)
    {
        var archivoOrigen = await FilePickerHelper.PickOpenFileAsync(".pdf");
        if (archivoOrigen is null)
        {
            return;
        }

        var datos = await GuardarEnSetupDialog.PedirAsync(XamlRoot, record, archivoOrigen, DocumentAttachmentService.TipoNuevoModelo);
        if (datos is null)
        {
            return;
        }

        var ok = await ViewModel.AdjuntarDocumentoAsync(record, archivoOrigen, datos);
        if (!ok)
        {
            return;
        }

        ToastService.Mostrar("PDF guardado en Setup.");

        var areasPendientes = await ViewModel.ObtenerAreasPendientesDeCorreccionAsync(record.Id);
        if (areasPendientes.Count == 0)
        {
            return;
        }

        var confirmDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "¿Ya se corrigió el documento?",
            Content = $"Este modelo tenía el Estado del Documento en \"Pendiente a correcciones\" ({string.Join(", ", areasPendientes)}). ¿El PDF que acabas de adjuntar ya es la versión corregida?",
            PrimaryButtonText = "Sí, marcar como Correcto",
            CloseButtonText = "No, dejarlo pendiente",
            DefaultButton = ContentDialogButton.Primary
        };

        var resultado = await confirmDialog.ShowAsync();
        if (resultado == ContentDialogResult.Primary)
        {
            await ViewModel.ResetearEstadoDocumentoAsync(record.Id, areasPendientes);
        }
    }
}
