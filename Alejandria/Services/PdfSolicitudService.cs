using System.Globalization;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Alejandria.Services;

// Lo que se pudo leer del formato de solicitud; null o vacío si no venía
public record DatosSolicitudPdf(string? Tipo, DateTime? FechaSolicitud, string NombreModelo, List<string> NumerosParte);

// Lee la primera hoja del formato (New Model, Model Change o Flow Change).
// Los escaneos no traen texto y regresan todo vacío
public static class PdfSolicitudService
{
    private static readonly Regex NumeroParteRegex = new(@"\b\d{8}-\d{2}\b", RegexOptions.Compiled);
    private static readonly Regex FechaRegex = new(@"\b(\d{1,2})/(\d{1,2})/(\d{4})\b", RegexOptions.Compiled);

    public static DatosSolicitudPdf Leer(string rutaPdf)
    {
        var vacio = new DatosSolicitudPdf(null, null, string.Empty, new List<string>());
        if (string.IsNullOrWhiteSpace(rutaPdf) || !File.Exists(rutaPdf))
        {
            return vacio;
        }

        try
        {
            using var documento = PdfDocument.Open(rutaPdf);
            if (documento.NumberOfPages == 0)
            {
                return vacio;
            }

            var pagina = documento.GetPage(1);
            var lineas = Lineas(pagina);
            var texto = string.Join("\n", lineas);

            return new DatosSolicitudPdf(
                DetectarTipo(texto),
                LeerFecha(lineas),
                ValorDeLinea(lineas, "Model Name"),
                NumeroParteRegex.Matches(texto).Select(m => m.Value).Distinct().ToList());
        }
        catch (Exception)
        {
            // PDF dañado o protegido
            return vacio;
        }
    }

    // Por el título del formato; si no se reconoce, null
    private static string? DetectarTipo(string texto)
    {
        var t = Regex.Replace(texto.ToLowerInvariant(), @"\s+", " ");

        if (t.Contains("flow model change")) return DocumentAttachmentService.TipoCambioFlujo;
        if (t.Contains("model change request") || t.Contains("part number / model change") || t.Contains("part number model change")) return DocumentAttachmentService.TipoCambioModelo;
        if (t.Contains("new model & part number") || t.Contains("new model and part number")) return DocumentAttachmentService.TipoNuevoModelo;
        return null;
    }

    // Request Date viene como MM/dd/yyyy
    private static DateTime? LeerFecha(List<string> lineas)
    {
        var linea = lineas.FirstOrDefault(l => l.Contains("Request Date", StringComparison.OrdinalIgnoreCase));
        if (linea is null)
        {
            return null;
        }

        var m = FechaRegex.Match(linea);
        if (!m.Success)
        {
            return null;
        }

        var texto = $"{m.Groups[1].Value.PadLeft(2, '0')}/{m.Groups[2].Value.PadLeft(2, '0')}/{m.Groups[3].Value}";
        return DateTime.TryParseExact(texto, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
            ? fecha
            : null;
    }

    // Lo que viene después de la etiqueta en el mismo renglón
    private static string ValorDeLinea(List<string> lineas, string etiqueta)
    {
        var linea = lineas.FirstOrDefault(l => l.TrimStart().StartsWith(etiqueta, StringComparison.OrdinalIgnoreCase));
        return linea is null ? string.Empty : linea.Trim()[etiqueta.Length..].Trim();
    }

    // Arma renglones juntando las palabras que están a la misma altura
    private static List<string> Lineas(Page pagina)
    {
        var lineas = new List<(double Y, List<Word> Palabras)>();

        foreach (var palabra in pagina.GetWords().OrderByDescending(w => w.BoundingBox.Bottom))
        {
            var y = palabra.BoundingBox.Bottom;
            var linea = lineas.FirstOrDefault(l => Math.Abs(l.Y - y) < 3);
            if (linea.Palabras is null)
            {
                lineas.Add((y, new List<Word> { palabra }));
            }
            else
            {
                linea.Palabras.Add(palabra);
            }
        }

        return lineas
            .Select(l => string.Join(" ", l.Palabras.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)))
            .ToList();
    }
}
