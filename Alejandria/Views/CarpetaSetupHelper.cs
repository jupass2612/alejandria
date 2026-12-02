using Alejandria.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

// Cada usuario elige su carpeta Setup (la del SharePoint sincronizada con OneDrive) y se guarda en esta PC
public static class CarpetaSetupHelper
{
    // Regresa la carpeta guardada o null si cancelaron
    public static async Task<string?> ElegirAsync(XamlRoot xamlRoot)
    {
        var carpeta = await FilePickerHelper.PickFolderAsync();
        if (carpeta is null)
        {
            return null;
        }

        // Si no tiene carpetas de producto con 01_New Model, puede que eligieran otra
        if (!DocumentAttachmentService.PareceSetup(carpeta))
        {
            var confirmar = new ContentDialog
            {
                XamlRoot = xamlRoot,
                RequestedTheme = DialogThemeHelper.Actual(xamlRoot),
                Title = "¿Es la carpeta Setup?",
                Content = $"{carpeta}\n\nNo tiene carpetas de producto con 01_New Model adentro. Debe ser Querétaro\\Models\\Setup del SharePoint de MIS Team, sincronizada con OneDrive.",
                PrimaryButtonText = "Usarla así",
                CloseButtonText = "Elegir otra",
                DefaultButton = ContentDialogButton.Close
            };

            if (await confirmar.ShowAsync() != ContentDialogResult.Primary)
            {
                return null;
            }
        }

        var preferencias = new UserPreferencesService();
        preferencias.Load();
        preferencias.GuardarCarpetaSetup(carpeta);
        return carpeta;
    }

    // Cuando no hay carpeta: elegirla o abrir el SharePoint para sincronizarla. true si ya quedó
    public static async Task<bool> PedirSiFaltaAsync(XamlRoot xamlRoot, AppSettingsService settings)
    {
        if (DocumentAttachmentService.ExisteCarpetaSetup(settings))
        {
            return true;
        }

        var aviso = new ContentDialog
        {
            XamlRoot = xamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(xamlRoot),
            Title = "Elige tu carpeta Setup",
            Content = "Los PDFs se guardan en el SharePoint de MIS Team (Querétaro\\Models\\Setup). Elige la carpeta donde lo tienes sincronizado en esta PC.\n\nSi todavía no lo sincronizas, ábrelo en SharePoint, dale Sincronizar o Agregar acceso directo a OneDrive, y luego elige la carpeta.",
            PrimaryButtonText = "Elegir carpeta",
            SecondaryButtonText = "Abrir en SharePoint",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Primary
        };

        var resultado = await aviso.ShowAsync();
        if (resultado == ContentDialogResult.Secondary)
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(settings.SharePointUrl));
            return false;
        }

        if (resultado != ContentDialogResult.Primary || await ElegirAsync(xamlRoot) is null)
        {
            return false;
        }

        settings.RecargarCarpetaSetup();
        return DocumentAttachmentService.ExisteCarpetaSetup(settings);
    }
}
