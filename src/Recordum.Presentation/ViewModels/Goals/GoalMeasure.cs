using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Templates;

namespace Recordum.Presentation.ViewModels.Goals;

/// <summary>Che cosa conta un obiettivo: un campo dell'abitudine o, senza campo (<see cref="MetricId"/> null), quante volte la si
/// registra; di un gruppo i giorni completi. Uguaglianza per valore: riletto l'elenco, la scelta resta la stessa.</summary>
/// <param name="One">L'unità accanto a uno («volta», «l»); null = un campo senza unità.</param>
/// <param name="Many">L'unità accanto agli altri valori («volte», «l»).</param>
/// <param name="SecondsInUnit">Per un campo di tempo, quanti secondi vale l'unità in cui si scrive il traguardo; 0 altrimenti.</param>
public sealed record GoalMeasure(Guid? MetricId, string Name, string? One, string? Many, decimal SecondsInUnit = 0m)
{
    public static GoalMeasure Times => new(null, Strings.Chart_Measure_Times, Strings.Editor_Goal_Time_One, Strings.Editor_Goal_Time_Many);

    /// <summary>I giorni di un gruppo in cui è fatto tutto.</summary>
    public static GoalMeasure CompleteDays =>
        new(null, Strings.Editor_Goal_Measure_CompleteDays, Strings.Editor_Goal_CompleteDay_One, Strings.Editor_Goal_CompleteDay_Many);

    /// <summary>I giorni di un gruppo che valgono secondo le scelte del suo obiettivo.</summary>
    public static GoalMeasure Days =>
        new(null, Strings.Editor_Goal_Measure_CompleteDays, Strings.Editor_Goal_Day_One, Strings.Editor_Goal_Day_Many);

    public static GoalMeasure Of(MetricDefinition field, UnitOfMeasure? unit)
    {
        ArgumentNullException.ThrowIfNull(field);
        var label = unit is null ? null : UnitLabel.For(unit);
        return new GoalMeasure(field.Id, field.Name, label, label,
            field.Type == MetricType.Seconds ? 1m / (SecondsDisplay.ConvertToUnit(1, unit?.Code) ?? 1m) : 0m);
    }

    /// <summary>Solo ciò che si somma: di un livello, di un peso o di un testo il totale di un periodo non vuol dire niente.</summary>
    public static bool CanAddUp(MetricDefinition field, UnitOfMeasure? unit)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Type != MetricType.Text && MeasureRules.Of(field.Type, field.ScaleTemplateId is not null, unit) != MeasureNature.Reads;
    }

    /// <summary>L'unità da scrivere accanto alla casella del traguardo.</summary>
    public string UnitFor(decimal? target) => (target == 1 ? One : Many) ?? string.Empty;

    /// <summary>«2 l», «8 volte», «1 h 30 min».</summary>
    public string Write(decimal target) => SecondsInUnit > 0
        ? AmountText.Span((long)Math.Round(target * SecondsInUnit, MidpointRounding.AwayFromZero))
        : UnitLabel.WithValue(AmountText.Number(target, 2), UnitFor(target));
}
