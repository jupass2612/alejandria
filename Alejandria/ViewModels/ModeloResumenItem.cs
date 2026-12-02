using System.Collections.ObjectModel;
using Alejandria.Models;
using Alejandria.Services;

namespace Alejandria.ViewModels;

// Fila de Modelos con sus estatus
public class ModeloResumenItem
{
    public required ModelRecord Modelo { get; init; }
    public required string EstatusBd { get; init; }
    public required string EstatusPlataformaIMES { get; init; }
    public required string EstatusGeneral { get; init; }
    public required DateTime FechaLimite { get; init; }
    public required int DiasRetraso { get; init; }

    public string FechaLimiteTexto => FechaLimite.ToString("dd/MM/yyyy");
    public bool EstaAtrasado => DiasRetraso > 0;
    public string RetrasoTexto => EstaAtrasado
        ? $"{DiasRetraso} día{(DiasRetraso == 1 ? string.Empty : "s")} de retraso"
        : "En plazo";

    // Si alguna área tiene el documento pendiente
    public bool NecesitaCorreccionDocumento { get; init; }

    // Avance por paso
    public string EstatusPaso1 { get; init; } = ConfigStatusHelper.Pendiente;
    public string EstatusPaso2 { get; init; } = ConfigStatusHelper.Pendiente;
    public string EstatusPaso3 { get; init; } = ConfigStatusHelper.Pendiente;
    public string EstatusPaso4 { get; init; } = ConfigStatusHelper.Pendiente;

    public int PasosTerminados =>
        new[] { EstatusPaso1, EstatusPaso2, EstatusPaso3, EstatusPaso4 }.Count(e => e == ConfigStatusHelper.Terminado);

    public string AvanceTexto => $"{PasosTerminados}/4 pasos";

    public string AvanceTooltip =>
        $"1 Parents: {EstatusPaso1} · 2 Master: {EstatusPaso2} · 3 SerialSpecs: {EstatusPaso3} · 4 Plataforma: {EstatusPaso4}";
}
