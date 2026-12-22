namespace Recordum.Plugins.Contracts.Charts;

/// <summary>Una vista che sa prendere un altro grafico senza essere rifatta: dopo una registrazione cambiano i dati, non il
/// posto dove l'utente aveva il fuoco.</summary>
public interface IChartView
{
    ChartRenderModel? Model { get; set; }
}
