using System.Linq;
using Alejandria.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

public sealed partial class SettingsPage : Page
{
    private readonly UserPreferencesService _preferences = new();
    private readonly AppSettingsService _settings = new();
    private bool _isLoadingInitialState = true;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += SettingsPage_Loaded;
    }

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        _preferences.Load();

        // Selecciona el tema guardado
        foreach (var item in ThemeCombo.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag as string == _preferences.Theme)
            {
                ThemeCombo.SelectedItem = item;
                break;
            }
        }

        NotificationsToggle.IsOn = _preferences.NotificationsEnabled;
        BusquedaImesAutomaticaToggle.IsOn = _preferences.BusquedaImesAutomatica;
        AvanceAutomaticoToggle.IsOn = _preferences.AvanceAutomaticoPasos;
        _settings.Load();
        VersionInstaladaText.Text = $"Versión instalada: {UpdateService.VersionActualTexto(_settings.UpdatesFolder)}";
        RefrescarCarpetaSetup();

        // De aquí en adelante los eventos ya son cambios del usuario
        _isLoadingInitialState = false;
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingInitialState)
        {
            return;
        }

        var theme = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Default";
        GuardarPreferencias(theme);

        if (XamlRoot?.Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
        }
    }

    private void NotificationsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingInitialState)
        {
            return;
        }

        var theme = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Default";
        GuardarPreferencias(theme);
    }

    private void BusquedaImesAutomaticaToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingInitialState)
        {
            return;
        }

        var theme = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Default";
        GuardarPreferencias(theme);
    }

    private async void BuscarActualizacionButton_Click(object sender, RoutedEventArgs e)
    {
        BuscarActualizacionButton.IsEnabled = false;
        ActualizacionInfoBar.IsOpen = false;

        _settings.Load();
        var resultado = await UpdateService.BuscarActualizacionAsync(_settings.UpdatesFolder);

        if (resultado.Error is not null)
        {
            MostrarResultado(InfoBarSeverity.Warning, resultado.Error);
            BuscarActualizacionButton.IsEnabled = true;
            return;
        }

        var versionInstalada = UpdateService.VersionActualTexto(_settings.UpdatesFolder);

        if (!resultado.HayActualizacion || resultado.Info is null)
        {
            MostrarResultado(InfoBarSeverity.Success, $"Ya tienes la versión más reciente instalada (v{versionInstalada}).");
            BuscarActualizacionButton.IsEnabled = true;
            return;
        }

        var confirmar = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "Hay una actualización disponible",
            Content = $"Versión disponible: v{resultado.VersionDisponible}\nVersión instalada: v{versionInstalada}",
            PrimaryButtonText = "Actualizar ahora",
            CloseButtonText = "Más tarde",
            DefaultButton = ContentDialogButton.Primary
        };

        if (await confirmar.ShowAsync() != ContentDialogResult.Primary)
        {
            BuscarActualizacionButton.IsEnabled = true;
            return;
        }

        MostrarResultado(InfoBarSeverity.Informational, "Descargando la actualización...");

        var (exito, error) = await UpdateService.DescargarActualizacionAsync(_settings.UpdatesFolder, resultado.Info);

        if (!exito)
        {
            MostrarResultado(InfoBarSeverity.Warning, error ?? "No se pudo descargar la actualización.");
            BuscarActualizacionButton.IsEnabled = true;
            return;
        }

        var reiniciar = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "Actualización lista",
            Content = $"Se descargó la versión v{resultado.VersionDisponible}. Reinicia Alejandría para aplicarla.",
            PrimaryButtonText = "Reiniciar ahora",
            CloseButtonText = "Más tarde",
            DefaultButton = ContentDialogButton.Primary
        };

        if (await reiniciar.ShowAsync() == ContentDialogResult.Primary)
        {
            UpdateService.InstalarYReiniciar(_settings.UpdatesFolder, resultado.Info);
            return;
        }

        BuscarActualizacionButton.IsEnabled = true;
    }

    private async void VerNotasVersionButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = $"Notas de versión (actual: v{ChangelogService.VersionActualTexto})",
            CloseButtonText = "Cerrar",
            DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                MaxHeight = 500,
                Content = new TextBlock
                {
                    Text = ChangelogService.ObtenerChangelogCompleto(),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };

        await dialog.ShowAsync();
    }

    private async void VerRegistroErroresButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = "Registro de errores (últimos 5 días)",
            CloseButtonText = "Cerrar",
            DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                MaxHeight = 500,
                Content = new TextBlock
                {
                    Text = LogService.LeerRecientes(),
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas")
                }
            }
        };

        await dialog.ShowAsync();
    }

    private void AbrirCarpetaLogsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            FileOpenService.AbrirCarpeta(LogService.CarpetaLogsRuta);
        }
        catch (Exception ex)
        {
            MostrarResultado(InfoBarSeverity.Warning, $"No se pudo abrir la carpeta de registros: {LogService.Redactar(ex.Message)}");
        }
    }

    // Texto y botones según la carpeta Setup elegida en esta PC
    private void RefrescarCarpetaSetup()
    {
        _settings.RecargarCarpetaSetup();
        var haySetup = DocumentAttachmentService.ExisteCarpetaSetup(_settings);
        CarpetaSetupText.Text = haySetup
            ? $"Carpeta de esta PC: {_settings.CarpetaSetup}"
            : string.IsNullOrWhiteSpace(_settings.CarpetaSetup)
                ? "Elige la carpeta Setup del SharePoint de MIS Team (Querétaro\\Models\\Setup) sincronizada en esta PC. Si no la tienes, ábrela en SharePoint y dale Sincronizar."
                : $"Ya no existe {_settings.CarpetaSetup}. Vuelve a elegir la carpeta.";
        AbrirCarpetaSetupButton.IsEnabled = haySetup;
        MigrarSetupButton.IsEnabled = haySetup;
    }

    private async void ElegirCarpetaSetupButton_Click(object sender, RoutedEventArgs e)
    {
        if (await CarpetaSetupHelper.ElegirAsync(XamlRoot) is not null)
        {
            RefrescarCarpetaSetup();
            MostrarMigracion(InfoBarSeverity.Success, "Carpeta Setup guardada para esta PC.");
        }
    }

    private async void AbrirSharePointButton_Click(object sender, RoutedEventArgs e)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri(_settings.SharePointUrl));
    }

    private void AbrirCarpetaSetupButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            FileOpenService.AbrirCarpeta(_settings.CarpetaSetup);
        }
        catch (Exception ex)
        {
            MostrarMigracion(InfoBarSeverity.Warning, $"No se pudo abrir la carpeta Setup: {LogService.Redactar(ex.Message)}");
        }
    }

    // Copia los PDFs viejos de Documentos a Setup; los originales se quedan como respaldo
    private async void MigrarSetupButton_Click(object sender, RoutedEventArgs e)
    {
        MigrarSetupButton.IsEnabled = false;

        try
        {
            _settings.Load();
            if (!DocumentAttachmentService.ExisteCarpetaSetup(_settings))
            {
                MostrarMigracion(InfoBarSeverity.Warning, "Primero elige la carpeta Setup de esta PC.");
                return;
            }

            var database = new ModelDatabaseService(_settings.DatabasePath);
            await database.InitializeAsync();

            var pendientes = await DocumentAttachmentService.ContarPendientesDeMigrarAsync(database);
            if (pendientes == 0)
            {
                MostrarMigracion(InfoBarSeverity.Success, "Todos los PDFs ya están en Setup.");
                return;
            }

            var confirmar = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
                Title = "Migrar PDFs a Setup",
                Content = $"Hay {pendientes} PDF(s) en la carpeta Documentos de la red. Se copian a Setup con el nombre AAAA-MM-DD_TIPO_NúmeroParte_Área.pdf.\n\n" +
                          "El producto, el tipo y la fecha se leen de cada PDF; los que no tengan producto los eliges después. Si el mismo PDF ya está en Setup solo se liga. Los originales se quedan en Documentos.",
                PrimaryButtonText = "Migrar",
                CloseButtonText = "Cancelar",
                DefaultButton = ContentDialogButton.Primary
            };

            if (await confirmar.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            MostrarMigracion(InfoBarSeverity.Informational, "Migrando...");
            var resultado = await DocumentAttachmentService.MigrarAsync(_settings, database);
            var copiados = resultado.Copiados;
            var ligados = resultado.Ligados;
            var errores = resultado.Errores;
            var sinProducto = resultado.SinProducto;

            // Los que no se encontró producto se eligen a mano
            if (sinProducto.Count > 0)
            {
                var elegidos = await ElegirProductosAsync(sinProducto);
                if (elegidos.Count > 0)
                {
                    var segunda = await DocumentAttachmentService.MigrarAsync(_settings, database, elegidos);
                    copiados += segunda.Copiados;
                    ligados += segunda.Ligados;
                    errores.AddRange(segunda.Errores);
                    sinProducto = segunda.SinProducto;
                }
            }

            var resumen = $"Copiados: {copiados} · Ya estaban (ligados): {ligados}";
            if (sinProducto.Count > 0) resumen += $" · Sin producto: {sinProducto.Count} (vuelve a correr la migración para elegirlo)";
            if (errores.Count > 0) resumen += $" · Errores: {errores.Count}\n{string.Join("\n", errores.Take(10))}";

            MostrarMigracion(errores.Count > 0 || sinProducto.Count > 0 ? InfoBarSeverity.Warning : InfoBarSeverity.Success, resumen);
        }
        catch (Exception ex)
        {
            LogService.LogError("SettingsPage.MigrarSetupButton_Click", ex);
            MostrarMigracion(InfoBarSeverity.Error, $"No se pudo migrar: {LogService.Redactar(ex.Message)}");
        }
        finally
        {
            MigrarSetupButton.IsEnabled = true;
        }
    }

    // Un renglón por modelo para escribir o elegir su producto
    private async Task<Dictionary<int, string>> ElegirProductosAsync(List<Models.ModelRecord> modelos)
    {
        var productos = DocumentAttachmentService.ListarProductos(_settings);
        var cajas = new List<(Models.ModelRecord Modelo, AutoSuggestBox Caja)>();
        var lista = new StackPanel { Spacing = 10 };

        foreach (var modelo in modelos)
        {
            var caja = new AutoSuggestBox
            {
                Header = $"{modelo.NumeroModelo} · {modelo.NombreModelo} ({modelo.NumeroParteMostrado})",
                PlaceholderText = "Producto",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            caja.TextChanged += (s, e) =>
            {
                if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
                {
                    var texto = s.Text ?? string.Empty;
                    s.ItemsSource = productos.Where(p => p.Contains(texto, StringComparison.OrdinalIgnoreCase)).ToList();
                }
            };
            caja.SuggestionChosen += (s, e) => s.Text = e.SelectedItem as string ?? s.Text;

            cajas.Add((modelo, caja));
            lista.Children.Add(caja);
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = DialogThemeHelper.Actual(XamlRoot),
            Title = $"Elige el producto de {modelos.Count} modelo(s)",
            Content = new ScrollViewer { Content = lista, MaxHeight = 420, MinWidth = 480 },
            PrimaryButtonText = "Migrar estos",
            CloseButtonText = "Después",
            DefaultButton = ContentDialogButton.Primary
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return new Dictionary<int, string>();
        }

        // Los que se dejaron vacíos se quedan para después
        return cajas
            .Where(c => !string.IsNullOrWhiteSpace(c.Caja.Text))
            .ToDictionary(c => c.Modelo.Id, c => c.Caja.Text.Trim());
    }

    private void MostrarMigracion(InfoBarSeverity severidad, string mensaje)
    {
        MigracionInfoBar.Severity = severidad;
        MigracionInfoBar.Message = mensaje;
        MigracionInfoBar.IsOpen = true;
    }

    private void MostrarResultado(InfoBarSeverity severidad, string mensaje)
    {
        ActualizacionInfoBar.Severity = severidad;
        ActualizacionInfoBar.Message = mensaje;
        ActualizacionInfoBar.IsOpen = true;
    }

    private void AvanceAutomaticoToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingInitialState)
        {
            return;
        }

        var theme = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Default";
        GuardarPreferencias(theme);
    }

    private void GuardarPreferencias(string theme) =>
        _preferences.Save(theme, NotificationsToggle.IsOn, BusquedaImesAutomaticaToggle.IsOn, AvanceAutomaticoToggle.IsOn);
}
