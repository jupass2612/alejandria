using Alejandria.Controls;
using Alejandria.Models;
using Alejandria.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Alejandria.Views;

// Ver detalles en Histórico, solo lectura; abajo los WO activos en iMES de cada número de parte
public sealed partial class VerDetallesDialog : ContentDialog
{
    public VerDetallesDialog(ModelRecord modelo, IReadOnlyList<DetalleConfiguracion> detalles)
    {
        InitializeComponent();

        SubtituloText.Text = $"{modelo.NumeroModelo} — {modelo.NombreModelo}";

        ContenidoStack.Children.Add(Alejandria.Controls.RutaPdfPanel.Crear(modelo));

        var detallesPorArea = detalles.ToDictionary(d => d.Area, d => d);

        foreach (var area in modelo.AreasDisponibles)
        {
            detallesPorArea.TryGetValue(area, out var detalle);
            detalle ??= new DetalleConfiguracion { ModeloId = modelo.Id, Area = area };

            ContenidoStack.Children.Add(ConstruirTarjetaArea(modelo, area, detalle));
        }

        if (modelo.AreasDisponibles.Count == 0)
        {
            ContenidoStack.Children.Add(new TextBlock
            {
                Text = "Este modelo no tiene áreas configuradas.",
                Style = (Style)Application.Current.Resources["BodyTextBlockStyle"]
            });
        }

        // WO activos en iMES de todos los números de parte; se cargan al abrir
        var workOrdersStack = new StackPanel { Spacing = 12 };
        ContenidoStack.Children.Add(Tarjeta(workOrdersStack));
        Loaded += async (_, _) => await CargarWorkOrdersAsync(modelo, workOrdersStack);
    }

    // Estatus que ya no cuentan como activos
    private static readonly string[] EstatusCerrados = { "CLOS", "CERR", "COMPLET", "CANCEL", "FINISH", "TERMIN" };

    private static async Task CargarWorkOrdersAsync(ModelRecord modelo, StackPanel destino)
    {
        destino.Children.Add(new TextBlock
        {
            Text = "Work Orders activos en iMES",
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"]
        });

        var numeros = new[] { ("SMT", modelo.NumeroParteSmt), ("BE", modelo.NumeroParteBe), ("TLA", modelo.NumeroParteTla) }
            .Where(n => !string.IsNullOrWhiteSpace(n.Item2))
            .ToList();

        if (numeros.Count == 0)
        {
            destino.Children.Add(TextoSecundario("El modelo no tiene números de parte."));
            return;
        }

        var settings = new AppSettingsService();
        settings.Load();
        if (string.IsNullOrWhiteSpace(settings.ImesApiBaseUrl))
        {
            destino.Children.Add(TextoSecundario("La API de iMES no está configurada."));
            return;
        }

        var cargando = new ProgressRing { IsActive = true, Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
        destino.Children.Add(cargando);

        var imes = new ImesApiService(settings.ImesApiBaseUrl, settings.ImesApiBearerToken);

        // Los tres números de parte al mismo tiempo
        var consultas = numeros.Select(async n =>
        {
            try
            {
                var workOrders = await imes.BuscarWorkOrdersAsync(n.Item2.Trim());
                return (Area: n.Item1, Numero: n.Item2.Trim(), WorkOrders: workOrders, Error: (string?)null);
            }
            catch (Exception ex)
            {
                LogService.LogError("VerDetallesDialog.CargarWorkOrdersAsync", ex);
                return (Area: n.Item1, Numero: n.Item2.Trim(), WorkOrders: new List<ImesWorkOrder>(), Error: (string?)LogService.Redactar(ex.Message));
            }
        }).ToList();

        var resultados = await Task.WhenAll(consultas);
        destino.Children.Remove(cargando);

        foreach (var (area, numero, workOrders, error) in resultados)
        {
            var grupo = new StackPanel { Spacing = 6 };
            grupo.Children.Add(new TextBlock
            {
                Text = $"{area} · {numero}",
                FontWeight = FontWeights.SemiBold,
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
            });

            var activos = workOrders
                .Where(wo => !EstatusCerrados.Any(c => wo.WoStatus.Contains(c, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(wo => (wo.WorkOrder, wo.Line))
                .Select(g => g.First())
                .OrderByDescending(wo => wo.WoCreateDate)
                .ToList();

            if (error is not null)
            {
                grupo.Children.Add(TextoSecundario($"No se pudo consultar iMES: {error}"));
            }
            else if (activos.Count == 0)
            {
                grupo.Children.Add(TextoSecundario("Sin Work Orders activos."));
            }

            foreach (var wo in activos)
            {
                var fila = new StackPanel { Spacing = 0 };
                fila.Children.Add(new TextBlock
                {
                    Text = wo.WorkOrder,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    IsTextSelectionEnabled = true
                });

                // Línea · ruta · estatus · fecha, lo que traiga
                var info = new[] { wo.Line, wo.RouteName, wo.WoStatus, FechaCorta(wo.WoCreateDate) }
                    .Where(t => !string.IsNullOrWhiteSpace(t));
                fila.Children.Add(TextoSecundario(string.Join(" · ", info)));
                grupo.Children.Add(fila);
            }

            destino.Children.Add(grupo);
        }
    }

    // "2026-11-09T10:22:00" a "2026-11-09"
    private static string FechaCorta(string fecha) =>
        DateTime.TryParse(fecha, out var f) ? f.ToString("yyyy-MM-dd") : fecha;

    private static TextBlock TextoSecundario(string texto) => new()
    {
        Text = texto,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
    };

    private static Border ConstruirTarjetaArea(ModelRecord modelo, string area, DetalleConfiguracion detalle)
    {
        var resumen = ConfigStatusHelper.ComputeResumen(modelo, detalle);

        var encabezado = new Grid();
        encabezado.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        encabezado.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tituloArea = new TextBlock
        {
            Text = area,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"]
        };
        Grid.SetColumn(tituloArea, 0);

        var badge = new StatusBadge { Status = resumen.EstatusGeneral, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(badge, 1);

        encabezado.Children.Add(tituloArea);
        encabezado.Children.Add(badge);

        var contenido = new StackPanel { Spacing = 12 };
        contenido.Children.Add(encabezado);

        // En SMT-BE va lo de SMT y lo de BE
        var plataforma = ConfigStatusHelper.EsAreaSmtBe(area)
            ? new[]
            {
                ("Work Order SMT", detalle.WorkOrder),
                ("Ruta SMT", detalle.Ruta),
                ("Línea SMT", detalle.Linea),
                ("Work Order BE", detalle.WorkOrderBe),
                ("Flujo BE", detalle.Flujo),
                ("Línea BE", detalle.LineaBe),
                ("PartLineBomMaintenance", detalle.PartLineBomMaintenance)
            }
            : new[]
            {
                ("Work Order", detalle.WorkOrder),
                ConfigStatusHelper.EsAreaSmt(area) ? ("Ruta", detalle.Ruta) : ("Flujo", detalle.Flujo),
                ("Línea", detalle.Linea),
                ("PartLineBomMaintenance", detalle.PartLineBomMaintenance)
            };

        contenido.Children.Add(ConstruirSeccion("Configuración Plataforma iMES", plataforma));

        contenido.Children.Add(ConstruirSeccion("Configuración Base de Datos — iMES",
            ("MODELS_PARENTS", detalle.ImesModelsParents),
            ("MODELS_MASTER", detalle.ImesModelsMaster),
            ("MODELS_SERIALNUMBERSPECS", detalle.ImesModelsSerialNumberSpecs)));

        return Tarjeta(contenido);
    }

    private static Border Tarjeta(UIElement contenido) => new()
    {
        Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
        BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
        BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Application.Current.Resources["CardCornerRadius"],
        Padding = new Thickness(20),
        Child = contenido
    };

    private static StackPanel ConstruirSeccion(string titulo, params (string Etiqueta, string Valor)[] campos)
    {
        var seccion = new StackPanel { Spacing = 6 };
        seccion.Children.Add(new TextBlock
        {
            Text = titulo,
            FontWeight = FontWeights.SemiBold,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"]
        });

        foreach (var (etiqueta, valor) in campos)
        {
            var fila = new Grid { ColumnSpacing = 12 };
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var etiquetaBlock = new TextBlock { Text = etiqueta, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(etiquetaBlock, 0);

            var valorBlock = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(valor) ? "(sin capturar)" : valor,
                TextWrapping = TextWrapping.Wrap,
                FontWeight = string.IsNullOrWhiteSpace(valor) ? FontWeights.Normal : FontWeights.SemiBold
            };
            Grid.SetColumn(valorBlock, 1);

            fila.Children.Add(etiquetaBlock);
            fila.Children.Add(valorBlock);
            seccion.Children.Add(fila);
        }

        return seccion;
    }
}
