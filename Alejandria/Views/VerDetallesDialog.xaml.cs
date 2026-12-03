using Alejandria.Controls;
using Alejandria.Models;
using Alejandria.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Alejandria.Views;

// Fila etiqueta / valor de la tarjeta del área
public sealed record FilaDetalle(string Etiqueta, string Valor, bool Capturado)
{
    public Windows.UI.Text.FontWeight Peso => Capturado ? FontWeights.SemiBold : FontWeights.Normal;
}

public sealed record WoDetalle(string WorkOrder, string Info);

// WOs activos de un número de parte
public sealed record WoGrupo(string Titulo, string Mensaje, List<WoDetalle> WorkOrders)
{
    public Visibility MensajeVisible => string.IsNullOrEmpty(Mensaje) ? Visibility.Collapsed : Visibility.Visible;
}

// Ver detalles en Histórico, solo lectura; una pestaña por área y abajo los WO activos en iMES
public sealed partial class VerDetallesDialog : ContentDialog
{
    private readonly ModelRecord _modelo;
    private readonly Dictionary<string, DetalleConfiguracion> _detallesPorArea;
    private string _areaActual = string.Empty;

    public VerDetallesDialog(ModelRecord modelo, IReadOnlyList<DetalleConfiguracion> detalles)
    {
        InitializeComponent();

        _modelo = modelo;
        _detallesPorArea = detalles.ToDictionary(d => d.Area, d => d);

        NumeroModeloText.Text = modelo.NumeroModelo;
        NombreModeloText.Text = modelo.NombreModelo;
        EstatusModeloBadge.Status = ConfigStatusHelper.ComputeResumenModelo(modelo, detalles).EstatusGeneral;

        // Documento
        if (modelo.TieneDocumentoAdjunto)
        {
            NombrePdfText.Text = modelo.NombreDocumentoMostrado;
            RutaPdfText.Text = modelo.RutaDocumentoCompleta;
        }
        else
        {
            NombrePdfText.Text = "Este modelo todavía no tiene PDF adjunto.";
            RutaPdfText.Visibility = Visibility.Collapsed;
            BotonesPdfPanel.Visibility = Visibility.Collapsed;
        }

        if (modelo.AreasDisponibles.Count == 0)
        {
            AreaCard.Visibility = Visibility.Collapsed;
            AreaPillsPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            MostrarArea(modelo.AreasDisponibles[0]);
        }

        // WO activos en iMES de todos los números de parte; se cargan al abrir
        Loaded += async (_, _) => await CargarWorkOrdersAsync();
    }

    // Pestañas de área; la seleccionada va en azul
    private void ConstruirPestanas()
    {
        AreaPillsPanel.Children.Clear();

        foreach (var area in _modelo.AreasDisponibles)
        {
            var seleccionada = area == _areaActual;
            var boton = new Button
            {
                Content = area,
                Tag = area,
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(8),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0)
            };

            if (seleccionada)
            {
                boton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            }
            else
            {
                boton.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            }

            boton.Click += (s, _) =>
            {
                if (s is Button { Tag: string a } && a != _areaActual)
                {
                    MostrarArea(a);
                }
            };
            AreaPillsPanel.Children.Add(boton);
        }
    }

    private void MostrarArea(string area)
    {
        _areaActual = area;
        ConstruirPestanas();

        _detallesPorArea.TryGetValue(area, out var detalle);
        detalle ??= new DetalleConfiguracion { ModeloId = _modelo.Id, Area = area };

        var resumen = ConfigStatusHelper.ComputeResumen(_modelo, detalle);
        AreaTituloText.Text = area;
        EstatusAreaBadge.Status = resumen.EstatusGeneral;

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

        PlataformaList.ItemsSource = plataforma.Select(Fila).ToList();
        BaseDatosList.ItemsSource = new[]
        {
            ("MODELS_PARENTS", detalle.ImesModelsParents),
            ("MODELS_MASTER", detalle.ImesModelsMaster),
            ("MODELS_SERIALNUMBERSPECS", detalle.ImesModelsSerialNumberSpecs)
        }.Select(Fila).ToList();
    }

    private static FilaDetalle Fila((string Etiqueta, string Valor) campo) =>
        string.IsNullOrWhiteSpace(campo.Valor)
            ? new FilaDetalle(campo.Etiqueta, "(sin capturar)", false)
            : new FilaDetalle(campo.Etiqueta, campo.Valor, true);

    private void AbrirPdf_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var settings = new AppSettingsService();
            settings.Load();
            DocumentAttachmentService.Abrir(settings, _modelo.DocumentoAdjunto);
        }
        catch (Exception ex)
        {
            LogService.LogError("VerDetallesDialog.AbrirPdf", ex);
            ToastService.Mostrar(LogService.Redactar(ex.Message), ToastService.Tipo.Error);
        }
    }

    private void CopiarRuta_Click(object sender, RoutedEventArgs e)
    {
        var paquete = new DataPackage();
        paquete.SetText(_modelo.RutaDocumentoCompleta);
        Clipboard.SetContent(paquete);
        ToastService.Mostrar("Ruta copiada.");
    }

    private void AbrirCarpeta_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var directorio = Path.GetDirectoryName(_modelo.RutaDocumentoCompleta);
            if (string.IsNullOrEmpty(directorio) || !Directory.Exists(directorio))
            {
                ToastService.Mostrar("La carpeta no existe en esta PC (revisa que Setup esté sincronizado).", ToastService.Tipo.Error);
                return;
            }

            FileOpenService.AbrirCarpeta(directorio);
        }
        catch (Exception ex)
        {
            LogService.LogError("VerDetallesDialog.AbrirCarpeta", ex);
            ToastService.Mostrar("No se pudo abrir la carpeta.", ToastService.Tipo.Error);
        }
    }

    // Estatus que ya no cuentan como activos
    private static readonly string[] EstatusCerrados = { "CLOS", "CERR", "COMPLET", "CANCEL", "FINISH", "TERMIN" };

    private async Task CargarWorkOrdersAsync()
    {
        var numeros = new[] { ("SMT", _modelo.NumeroParteSmt), ("BE", _modelo.NumeroParteBe), ("TLA", _modelo.NumeroParteTla) }
            .Where(n => !string.IsNullOrWhiteSpace(n.Item2))
            .ToList();

        if (numeros.Count == 0)
        {
            MostrarMensajeWo("El modelo no tiene números de parte.");
            return;
        }

        var settings = new AppSettingsService();
        settings.Load();
        if (string.IsNullOrWhiteSpace(settings.ImesApiBaseUrl))
        {
            MostrarMensajeWo("La API de iMES no está configurada.");
            return;
        }

        CargandoWoRing.Visibility = Visibility.Visible;
        CargandoWoRing.IsActive = true;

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
        CargandoWoRing.IsActive = false;
        CargandoWoRing.Visibility = Visibility.Collapsed;

        var grupos = new List<WoGrupo>();
        foreach (var (area, numero, workOrders, error) in resultados)
        {
            var activos = workOrders
                .Where(wo => !EstatusCerrados.Any(c => wo.WoStatus.Contains(c, StringComparison.OrdinalIgnoreCase)))
                .GroupBy(wo => (wo.WorkOrder, wo.Line))
                .Select(g => g.First())
                .OrderByDescending(wo => wo.WoCreateDate)
                .ToList();

            var mensaje = error is not null
                ? $"No se pudo consultar iMES: {error}"
                : activos.Count == 0 ? "Sin Work Orders activos." : string.Empty;

            // Línea · ruta · estatus · fecha, lo que traiga
            var filas = activos.Select(wo => new WoDetalle(
                wo.WorkOrder,
                string.Join(" · ", new[] { wo.Line, wo.RouteName, wo.WoStatus, FechaCorta(wo.WoCreateDate) }.Where(t => !string.IsNullOrWhiteSpace(t)))))
                .ToList();

            grupos.Add(new WoGrupo($"{area} · {numero}", mensaje, filas));
        }

        WoGruposList.ItemsSource = grupos;
    }

    private void MostrarMensajeWo(string texto)
    {
        WoMensajeText.Text = texto;
        WoMensajeText.Visibility = Visibility.Visible;
    }

    // "2026-11-09T10:22:00" a "2026-11-09"
    private static string FechaCorta(string fecha) =>
        DateTime.TryParse(fecha, out var f) ? f.ToString("yyyy-MM-dd") : fecha;
}
