using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Alejandria.Models;
using Alejandria.Services;

namespace Alejandria.ViewModels;

// Pestaña de área con su conteo
public record AreaTab(string Nombre, string Texto, bool Seleccionada)
{
    public bool NoSeleccionada => !Seleccionada;
}

// Altas de Modelos
public partial class AltasModelosViewModel : ObservableObject
{
    private readonly AppSettingsService _settings = new();
    private ModelDatabaseService? _database;

    // Todos los registros; Visibles es lo que se pinta con búsqueda y filtros
    public ObservableCollection<ModelRecord> Records { get; } = new();
    public ObservableCollection<ModelRecord> Visibles { get; } = new();

    public const string TodasLasAreas = "Todas las áreas";
    public const string TodosLosReceptores = "Todos";

    public IReadOnlyList<string> OpcionesArea { get; } = new[] { TodasLasAreas, "SMT-BE", "SMT", "BE", "TLA" };

    public ObservableCollection<AreaTab> AreaTabs { get; } = new();

    public ObservableCollection<string> OpcionesRecibe { get; } = new() { TodosLosReceptores };

    [ObservableProperty]
    private string busqueda = string.Empty;

    [ObservableProperty]
    private string filtroArea = TodasLasAreas;

    [ObservableProperty]
    private string filtroRecibe = TodosLosReceptores;

    [ObservableProperty]
    private string resumenFiltro = string.Empty;

    // Hay registros pero el filtro no deja ver ninguno
    public bool MostrarSinResultados => Records.Count > 0 && Visibles.Count == 0;

    partial void OnBusquedaChanged(string value) => AplicarFiltro();
    partial void OnFiltroAreaChanged(string value) => AplicarFiltro();
    partial void OnFiltroRecibeChanged(string value) => AplicarFiltro();

    private void AplicarFiltro()
    {
        var texto = (Busqueda ?? string.Empty).Trim();
        var area = string.IsNullOrEmpty(FiltroArea) ? TodasLasAreas : FiltroArea;
        var recibe = string.IsNullOrEmpty(FiltroRecibe) ? TodosLosReceptores : FiltroRecibe;

        var filtrados = Records.Where(r =>
            (area == TodasLasAreas || r.AreasDisponibles.Contains(area))
            && (recibe == TodosLosReceptores || r.QuienRecibeDocumento == recibe)
            && (texto.Length == 0
                || r.NombreModelo.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || r.NumeroModelo.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || r.NumeroParteSmt.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || r.NumeroParteBe.Contains(texto, StringComparison.OrdinalIgnoreCase)
                || r.NumeroParteTla.Contains(texto, StringComparison.OrdinalIgnoreCase))).ToList();

        Visibles.Clear();
        foreach (var r in filtrados)
        {
            Visibles.Add(r);
        }

        ArmarTabs();
        ResumenFiltro = $"Mostrando {Visibles.Count} de {Records.Count}";
        OnPropertyChanged(nameof(MostrarSinResultados));
    }

    // Pestañas Todos / SMT-BE / SMT / BE / TLA con su conteo
    private void ArmarTabs()
    {
        var actual = string.IsNullOrEmpty(FiltroArea) ? TodasLasAreas : FiltroArea;

        AreaTabs.Clear();
        foreach (var nombre in OpcionesArea)
        {
            var cuantos = nombre == TodasLasAreas ? Records.Count : Records.Count(r => r.AreasDisponibles.Contains(nombre));
            var etiqueta = nombre == TodasLasAreas ? "Todos" : nombre;
            AreaTabs.Add(new AreaTab(nombre, $"{etiqueta} · {cuantos}", nombre == actual));
        }
    }

    // Lista de quién recibe con los nombres que hay en los registros
    private void ActualizarOpcionesRecibe()
    {
        var nombres = Records
            .Select(r => r.QuienRecibeDocumento)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .OrderBy(n => n)
            .ToList();

        // El ComboBox suelta la selección al vaciar la lista, se guarda para devolverla
        var previo = FiltroRecibe;

        OpcionesRecibe.Clear();
        OpcionesRecibe.Add(TodosLosReceptores);
        foreach (var n in nombres)
        {
            OpcionesRecibe.Add(n);
        }

        // Si ya no existe vuelve a Todos
        FiltroRecibe = !string.IsNullOrEmpty(previo) && OpcionesRecibe.Contains(previo) ? previo : TodosLosReceptores;
    }

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string? errorMessage;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    // Tarjetas de resumen
    [ObservableProperty]
    private int totalRegistrados;

    [ObservableProperty]
    private int totalEnCurso;

    [ObservableProperty]
    private int totalPorVencer;

    [ObservableProperty]
    private int totalAtrasados;

    [ObservableProperty]
    private int totalSinPdf;

    private void ActualizarResumen()
    {
        TotalRegistrados = Records.Count;
        TotalEnCurso = Records.Count(r => !r.EsHistorico);
        TotalPorVencer = Records.Count(r => r.PorVencer);
        TotalAtrasados = Records.Count(r => r.EstaAtrasado);
        TotalSinPdf = Records.Count(r => !r.EsHistorico && r.SinDocumento);
        ActualizarOpcionesRecibe();
        AplicarFiltro();
    }

    partial void OnErrorMessageChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(MostrarEstadoVacio));
    }

    // Cargando o sin altas
    public bool MostrarEstadoVacio => IsLoading || (!HasError && Records.Count == 0);

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(MostrarEstadoVacio));

    public AltasModelosViewModel()
    {
        Records.CollectionChanged += (_, _) => OnPropertyChanged(nameof(MostrarEstadoVacio));
    }

    public async Task InitializeAsync()
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            _settings.Load();

            var directory = Path.GetDirectoryName(_settings.DatabasePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            _database = new ModelDatabaseService(_settings.DatabasePath);
            await _database.InitializeAsync();
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            LogService.LogError("AltasModelosViewModel.InitializeAsync", ex);
            ErrorMessage = "No se pudo conectar a la base de datos compartida — revisa tu conexión de red o VPN de la empresa. Más detalles en el registro de errores (Ajustes).";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task ReloadAsync()
    {
        if (_database is null)
        {
            return;
        }

        var (modelos, detalles) = await _database.GetModelosConDetallesAsync();

        Records.Clear();
        foreach (var modelo in modelos)
        {
            detalles.TryGetValue(modelo.Id, out var detallesDelModelo);
            var resumen = ConfigStatusHelper.ComputeResumenModelo(modelo, detallesDelModelo);
            modelo.EsHistorico = resumen.EstatusGeneral == ConfigStatusHelper.Terminado;
            modelo.EstatusGeneral = resumen.EstatusGeneral;
            modelo.DiasRetraso = resumen.DiasRetraso;
            modelo.PorVencer = !modelo.EsHistorico && resumen.DiasRetraso <= 0 && (resumen.FechaLimite.Date - DateTime.Today).Days <= 2;

            Records.Add(modelo);
        }

        ActualizarResumen();
    }

    public async Task<bool> AddModelAsync(ModelRecord record)
    {
        if (_database is null)
        {
            ErrorMessage = "La base de datos no está disponible todavía.";
            return false;
        }

        try
        {
            record.Id = await _database.InsertAsync(record);
            Records.Insert(0, record);
            ActualizarResumen();
            return true;
        }
        catch (Exception ex)
        {
            LogService.LogError("AltasModelosViewModel.AddModelAsync", ex);
            ErrorMessage = $"No se pudo guardar el registro: {LogService.Redactar(ex.Message)}";
            return false;
        }
    }

    public async Task<bool> UpdateModelAsync(ModelRecord record)
    {
        if (_database is null)
        {
            ErrorMessage = "La base de datos no está disponible todavía.";
            return false;
        }

        if (record.EsHistorico)
        {
            ErrorMessage = "Este modelo ya está en Histórico (Estatus General Terminado) y no se puede editar.";
            return false;
        }

        try
        {
            await _database.UpdateAsync(record);
            await ReloadAsync();
            return true;
        }
        catch (Exception ex)
        {
            LogService.LogError("AltasModelosViewModel.UpdateModelAsync", ex);
            ErrorMessage = $"No se pudo actualizar el registro: {LogService.Redactar(ex.Message)}";
            return false;
        }
    }

    // Copia el PDF a Setup con el nombre del estándar y lo liga al modelo
    public async Task<bool> AdjuntarDocumentoAsync(ModelRecord record, string archivoOrigen, DatosDocumentoSetup datos)
    {
        if (_database is null)
        {
            ErrorMessage = "La base de datos no está disponible todavía.";
            return false;
        }

        if (record.EsHistorico)
        {
            ErrorMessage = "Este modelo ya está en Histórico (Estatus General Terminado) y no se puede editar.";
            return false;
        }

        try
        {
            var ruta = await DocumentAttachmentService.GuardarAsync(_settings, record, archivoOrigen, datos);
            await _database.UpdateDocumentoAdjuntoAsync(record.Id, ruta, datos.Producto);
            await ReloadAsync();
            return true;
        }
        catch (Exception ex)
        {
            LogService.LogError("AltasModelosViewModel.AdjuntarDocumentoAsync", ex);
            ErrorMessage = $"No se pudo adjuntar el documento: {LogService.Redactar(ex.Message)}";
            return false;
        }
    }

    // Áreas con el documento en Pendiente a correcciones, para preguntar si ya se corrigió
    public async Task<List<string>> ObtenerAreasPendientesDeCorreccionAsync(int modeloId)
    {
        if (_database is null)
        {
            return new List<string>();
        }

        var detalles = await _database.GetDetallesDeModeloAsync(modeloId);
        return detalles
            .Where(d => d.EstadoDocumento == ConfigStatusHelper.DocumentoPendienteCorrecciones)
            .Select(d => d.Area)
            .ToList();
    }

    // Regresa el documento a Correcto en esas áreas
    public async Task ResetearEstadoDocumentoAsync(int modeloId, IEnumerable<string> areas)
    {
        if (_database is null)
        {
            return;
        }

        foreach (var area in areas)
        {
            var detalle = await _database.GetDetalleAsync(modeloId, area);
            if (detalle is null)
            {
                continue;
            }

            detalle.EstadoDocumento = ConfigStatusHelper.DocumentoCorrecto;
            await _database.SaveDetalleAsync(detalle);
        }
    }

    // Abre el PDF con el visor de Windows
    public void AbrirDocumento(ModelRecord record)
    {
        try
        {
            DocumentAttachmentService.Abrir(_settings, record.DocumentoAdjunto);
        }
        catch (Exception ex)
        {
            LogService.LogError("AltasModelosViewModel.AbrirDocumento", ex);
            ErrorMessage = $"No se pudo abrir el documento: {LogService.Redactar(ex.Message)}";
        }
    }
}
