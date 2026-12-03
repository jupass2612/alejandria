using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Alejandria.Models;

namespace Alejandria.Services;

// Datos para armar el nombre en Setup; producto, tipo y fecha salen del PDF
public record DatosDocumentoSetup(string Producto, string Tipo, DateTime Fecha, string Detalle, bool Firmado);

// PDFs de solicitudes en Setup (SharePoint de MIS Team; cada usuario elige su carpeta sincronizada): Setup\<Producto>\<Subcarpeta>\AAAA-MM-DD_TIPO_NúmeroParte_Área_Detalle.pdf.
// En la base se guarda la ruta relativa a Setup; los viejos (solo nombre) siguen en Documentos junto a la base
public static class DocumentAttachmentService
{
    private const string NombreCarpetaDocumentos = "Documentos";
    private const string CarpetaBorradores = "_Borradores";

    public const string TipoNuevoModelo = "NMR";
    public const string TipoCambioModelo = "MCR";
    public const string TipoCambioFlujo = "FCR";

    public static IReadOnlyList<string> Tipos { get; } = new[] { TipoNuevoModelo, TipoCambioModelo, TipoCambioFlujo };

    private static readonly string[] Subcarpetas = { "01_New Model", "02_Model Change", "03_Flow Change" };

    // Subcarpeta según el tipo de solicitud
    public static string Subcarpeta(string tipo) => tipo switch
    {
        TipoCambioModelo => Subcarpetas[1],
        TipoCambioFlujo => Subcarpetas[2],
        _ => Subcarpetas[0]
    };

    public static string DescripcionTipo(string tipo) => tipo switch
    {
        TipoCambioModelo => "MCR · Model Change",
        TipoCambioFlujo => "FCR · Flow Change",
        _ => "NMR · New Model"
    };

    public static bool ExisteCarpetaSetup(AppSettingsService settings) =>
        !string.IsNullOrWhiteSpace(settings.CarpetaSetup) && Directory.Exists(settings.CarpetaSetup);

    // Que la carpeta elegida tenga pinta de Setup: carpetas de producto con 01_New Model adentro
    public static bool PareceSetup(string carpeta) =>
        Directory.Exists(carpeta)
        && Directory.EnumerateDirectories(carpeta).Any(d => Directory.Exists(Path.Combine(d, Subcarpetas[0])));

    // Carpetas de producto que ya hay en Setup (las que empiezan con _ no son productos)
    public static List<string> ListarProductos(AppSettingsService settings)
    {
        if (!ExisteCarpetaSetup(settings))
        {
            return new List<string>();
        }

        return Directory.GetDirectories(settings.CarpetaSetup)
            .Select(Path.GetFileName)
            .Where(n => !string.IsNullOrEmpty(n) && !n.StartsWith('_'))
            .Select(n => n!)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Producto según el PDF: los números de parte que ya están en Setup y el Model Name contra los nombres
    // de las carpetas. Si el PDF no dice nada se usa el del modelo. null si no hay forma de saberlo
    public static string? DetectarProducto(AppSettingsService settings, ModelRecord modelo, DatosSolicitudPdf pdf)
    {
        if (!ExisteCarpetaSetup(settings))
        {
            return null;
        }

        var productos = ListarProductos(settings);
        if (productos.Count == 0)
        {
            return null;
        }

        var numeros = pdf.NumerosParte
            .Concat(new[] { modelo.NumeroParteSmt, modelo.NumeroParteBe, modelo.NumeroParteTla })
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Votos: cuántos PDFs de cada producto traen esos números de parte
        var votos = numeros.Count == 0
            ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            : Directory.EnumerateFiles(settings.CarpetaSetup, "*.pdf", SearchOption.AllDirectories)
                .Where(f => numeros.Any(n => Path.GetFileName(f).Contains(n, StringComparison.OrdinalIgnoreCase)))
                .Select(f => Path.GetRelativePath(settings.CarpetaSetup, f).Split(Path.DirectorySeparatorChar)[0])
                .Where(p => !p.StartsWith('_'))
                .GroupBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var totalVotos = Math.Max(1, votos.Values.Sum());

        var nombre = string.IsNullOrWhiteSpace(pdf.NombreModelo) ? modelo.NombreModelo : pdf.NombreModelo;
        var palabrasNombre = Palabras(nombre);

        // Puntaje: parte de los votos + qué tanto del nombre de la carpeta viene en el Model Name
        string? mejor = null;
        var mejorPuntaje = 0.0;
        foreach (var producto in productos)
        {
            var palabrasProducto = Palabras(producto);
            var coinciden = palabrasProducto.Count(palabrasNombre.Contains);
            var puntaje = (votos.TryGetValue(producto, out var v) ? (double)v / totalVotos : 0)
                + 2.0 * coinciden / Math.Max(1, palabrasProducto.Count)
                + 0.05 * coinciden;

            if (puntaje > mejorPuntaje)
            {
                mejor = producto;
                mejorPuntaje = puntaje;
            }
        }

        if (mejorPuntaje > 0.3)
        {
            return mejor;
        }

        return string.IsNullOrWhiteSpace(modelo.Producto) ? null : modelo.Producto;
    }

    private static HashSet<string> Palabras(string texto) =>
        Regex.Matches(texto.ToLowerInvariant(), "[a-z0-9]+").Select(m => m.Value).ToHashSet();

    // AAAA-MM-DD_TIPO_NúmeroParte_Área_Detalle(_Firmado).pdf
    public static string ArmarNombre(ModelRecord modelo, DatosDocumentoSetup datos)
    {
        var partes = new List<string>
        {
            datos.Fecha.ToString("yyyy-MM-dd"),
            datos.Tipo,
            modelo.NumeroParteMostrado.Trim()
        };

        var areas = string.Join("-", modelo.AreasDisponibles);
        if (!string.IsNullOrWhiteSpace(areas)) partes.Add(areas);

        var detalle = LimpiarParte(datos.Detalle);
        if (!string.IsNullOrWhiteSpace(detalle)) partes.Add(detalle);

        if (datos.Firmado) partes.Add("Firmado");

        return SanitizarNombreArchivo(string.Join("_", partes)) + ".pdf";
    }

    // Ruta relativa a Setup que quedaría (para mostrarla antes de guardar)
    public static string RutaRelativa(ModelRecord modelo, DatosDocumentoSetup datos) =>
        Path.Combine(SanitizarNombreArchivo(datos.Producto.Trim()), Subcarpeta(datos.Tipo), ArmarNombre(modelo, datos));

    // Copia el PDF a Setup y regresa la ruta relativa que va en la base
    public static async Task<string> GuardarAsync(AppSettingsService settings, ModelRecord modelo, string archivoOrigen, DatosDocumentoSetup datos)
    {
        if (!ExisteCarpetaSetup(settings))
        {
            throw new InvalidOperationException("No hay carpeta Setup en esta PC. Elígela en Ajustes → Documentos en Setup (la del SharePoint sincronizada).");
        }

        if (string.IsNullOrWhiteSpace(datos.Producto))
        {
            throw new InvalidOperationException("Falta el producto.");
        }

        var relativa = RutaRelativa(modelo, datos);
        var destino = Path.Combine(settings.CarpetaSetup, relativa);
        var carpetaProducto = Path.Combine(settings.CarpetaSetup, SanitizarNombreArchivo(datos.Producto.Trim()));

        // Producto nuevo: se crea con 01, 02 y 03
        foreach (var sub in Subcarpetas)
        {
            Directory.CreateDirectory(Path.Combine(carpetaProducto, sub));
        }

        if (File.Exists(destino))
        {
            // Si es el mismo PDF solo se liga
            if (MismoContenido(archivoOrigen, destino))
            {
                return relativa;
            }

            throw new InvalidOperationException($"Ya existe otro PDF con el nombre {Path.GetFileName(destino)}. Pon algo en Detalle (por ejemplo la revisión) para diferenciarlo.");
        }

        await CopiarAsync(archivoOrigen, destino);

        // Llegó la firmada: la sin firmar se va a _Borradores
        if (datos.Firmado)
        {
            var sinFirmar = Path.Combine(Path.GetDirectoryName(destino)!, ArmarNombre(modelo, datos with { Firmado = false }));
            if (File.Exists(sinFirmar))
            {
                var borradores = Path.Combine(carpetaProducto, CarpetaBorradores);
                Directory.CreateDirectory(borradores);
                var destinoBorrador = Path.Combine(borradores, Path.GetFileName(sinFirmar));
                if (!File.Exists(destinoBorrador))
                {
                    File.Move(sinFirmar, destinoBorrador);
                }
            }
        }

        return relativa;
    }

    // Ruta completa: relativa a Setup si trae carpeta, si no es de los viejos en Documentos
    public static string ObtenerRutaCompleta(AppSettingsService settings, string documentoAdjunto) =>
        EsDeSetup(documentoAdjunto)
            ? Path.Combine(settings.CarpetaSetup, documentoAdjunto)
            : Path.Combine(CarpetaDocumentosAnterior(settings), documentoAdjunto);

    // Ruta completa del PDF para mostrarla; vacía si no hay PDF o no se pudo armar (sin carpeta Setup)
    public static string RutaParaMostrar(string documentoAdjunto)
    {
        if (string.IsNullOrWhiteSpace(documentoAdjunto))
        {
            return string.Empty;
        }

        try
        {
            var settings = new AppSettingsService();
            settings.Load();

            if (EsDeSetup(documentoAdjunto) && string.IsNullOrWhiteSpace(settings.CarpetaSetup))
            {
                return $"(Carpeta Setup sin elegir en esta PC) {documentoAdjunto}";
            }

            return ObtenerRutaCompleta(settings, documentoAdjunto);
        }
        catch (Exception ex)
        {
            LogService.LogError("DocumentAttachmentService.RutaParaMostrar", ex);
            return documentoAdjunto;
        }
    }

    public static bool EsDeSetup(string documentoAdjunto) =>
        documentoAdjunto.Contains('\\') || documentoAdjunto.Contains('/');

    // Abre el PDF con el visor de Windows
    public static void Abrir(AppSettingsService settings, string documentoAdjunto)
    {
        if (EsDeSetup(documentoAdjunto) && !ExisteCarpetaSetup(settings))
        {
            throw new DirectoryNotFoundException("No hay carpeta Setup en esta PC o ya no existe. Elígela en Ajustes → Documentos en Setup.");
        }

        var ruta = ObtenerRutaCompleta(settings, documentoAdjunto);
        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException(EsDeSetup(documentoAdjunto)
                ? $"No se encontró el PDF en Setup: {documentoAdjunto}. Revisa que el SharePoint de Setup esté sincronizado en esta PC."
                : "No se encontró el PDF en la carpeta Documentos de la red.");
        }

        FileOpenService.Abrir(ruta);
    }

    // Resultado de la migración para mostrarlo al final
    public record ResultadoMigracion(int Copiados, int Ligados, List<ModelRecord> SinProducto, List<string> Errores);

    // Pasa a Setup los PDFs viejos de Documentos. Copia y deja el original como respaldo.
    // productosElegidos: los que eligió el usuario para modelos sin producto (Id → producto)
    public static async Task<ResultadoMigracion> MigrarAsync(AppSettingsService settings, ModelDatabaseService database, IReadOnlyDictionary<int, string>? productosElegidos = null)
    {
        if (!ExisteCarpetaSetup(settings))
        {
            throw new InvalidOperationException("No hay carpeta Setup en esta PC. Elígela en Ajustes → Documentos en Setup (la del SharePoint sincronizada).");
        }

        var copiados = 0;
        var ligados = 0;
        var sinProducto = new List<ModelRecord>();
        var errores = new List<string>();

        var modelos = await database.GetAllAsync();
        foreach (var modelo in modelos.Where(m => m.TieneDocumentoAdjunto && !EsDeSetup(m.DocumentoAdjunto)))
        {
            try
            {
                var origen = ObtenerRutaCompleta(settings, modelo.DocumentoAdjunto);
                if (!File.Exists(origen))
                {
                    errores.Add($"{modelo.NumeroModelo} · no se encontró {modelo.NombreDocumentoMostrado} en Documentos");
                    continue;
                }

                // Producto, tipo y fecha del PDF; si no los trae: NMR y la fecha de solicitud del modelo
                var pdf = PdfSolicitudService.Leer(origen);

                string? producto = null;
                if (productosElegidos is not null && productosElegidos.TryGetValue(modelo.Id, out var elegido))
                {
                    producto = elegido;
                }

                producto ??= DetectarProducto(settings, modelo, pdf);
                if (string.IsNullOrWhiteSpace(producto))
                {
                    sinProducto.Add(modelo);
                    continue;
                }

                var datos = new DatosDocumentoSetup(producto, pdf.Tipo ?? TipoNuevoModelo, pdf.FechaSolicitud ?? modelo.FechaSolicitud, string.Empty, false);
                var destino = Path.Combine(settings.CarpetaSetup, RutaRelativa(modelo, datos));

                // Ya está el mismo PDF: solo se liga. Si hay otro con ese nombre, se marca como de Alejandría
                if (File.Exists(destino) && !MismoContenido(origen, destino))
                {
                    datos = datos with { Detalle = "Alejandria" };
                }

                var yaEstaba = File.Exists(Path.Combine(settings.CarpetaSetup, RutaRelativa(modelo, datos)));
                var relativa = await GuardarAsync(settings, modelo, origen, datos);
                await database.UpdateDocumentoAdjuntoAsync(modelo.Id, relativa, producto);

                if (yaEstaba) ligados++; else copiados++;
            }
            catch (Exception ex)
            {
                LogService.LogError("DocumentAttachmentService.MigrarAsync", ex);
                errores.Add($"{modelo.NumeroModelo} · {LogService.Redactar(ex.Message)}");
            }
        }

        return new ResultadoMigracion(copiados, ligados, sinProducto, errores);
    }

    // Cuántos PDFs faltan por pasar a Setup
    public static async Task<int> ContarPendientesDeMigrarAsync(ModelDatabaseService database) =>
        (await database.GetAllAsync()).Count(m => m.TieneDocumentoAdjunto && !EsDeSetup(m.DocumentoAdjunto));

    private static string CarpetaDocumentosAnterior(AppSettingsService settings)
    {
        var carpetaBase = Path.GetDirectoryName(settings.DatabasePath)
            ?? throw new InvalidOperationException("No se pudo determinar la carpeta de la base de datos compartida.");
        return Path.Combine(carpetaBase, NombreCarpetaDocumentos);
    }

    private static async Task CopiarAsync(string origen, string destino)
    {
        using var entrada = File.OpenRead(origen);
        using var salida = File.Create(destino);
        await entrada.CopyToAsync(salida);
    }

    private static bool MismoContenido(string a, string b)
    {
        if (new FileInfo(a).Length != new FileInfo(b).Length)
        {
            return false;
        }

        using var fa = File.OpenRead(a);
        using var fb = File.OpenRead(b);
        return SHA256.HashData(fa).AsSpan().SequenceEqual(SHA256.HashData(fb));
    }

    // Sin espacios ni caracteres raros (RevK, XRAY4)
    private static string LimpiarParte(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto.Trim(), @"\s+", "");

    private static string SanitizarNombreArchivo(string nombre)
    {
        var invalidos = Regex.Escape(new string(Path.GetInvalidFileNameChars()));
        return Regex.Replace(nombre, $"[{invalidos}]", "_");
    }
}
