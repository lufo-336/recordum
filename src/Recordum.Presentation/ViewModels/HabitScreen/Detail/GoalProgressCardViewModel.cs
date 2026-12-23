using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.HabitScreen.Detail;

public sealed partial class GoalProgressCardViewModel(
    IGoalService goals,
    ICompletionService completions,
    IMetricDefinitionService metrics,
    IReferenceDataQueryService refData,
    IClock clock) : ObservableObject
{
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private decimal _actual;
    [ObservableProperty] private decimal _target;
    [ObservableProperty] private double _percentComplete;
    [ObservableProperty] private string _periodLabel = string.Empty;
    [ObservableProperty] private int? _daysLeft;
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private bool _isEmpty;

    /// <summary>«5,5 di 8 km», «1 h 30 min di 8 h», «2 di 8 volte».</summary>
    [ObservableProperty] private string _progress = string.Empty;

    /// <summary>«Mancano 9 giorni», «Raggiunto»; vuoto quando il periodo si sposta con i giorni.</summary>
    [ObservableProperty] private string _remaining = string.Empty;

    /// <summary>Quanto si è fatto come sta nel database: i secondi di un tempo, il numero di tutto il resto. Per chi lo scrive accanto
    /// ad altre cifre e deve scriverlo come loro.</summary>
    internal decimal Raw { get; private set; }
    internal bool IsTime { get; private set; }

    /// <summary>L'obiettivo caricato; null senza. Lo legge il gruppo, che non ha registrazioni sue e conta i giorni completi.</summary>
    internal Goal? Active { get; private set; }

    /// <summary>Azzera la scheda obiettivo quando l'abitudine non ne mostra uno (es. frequenza Libera).</summary>
    public void Clear()
    {
        IsEmpty = true;
        Active = null;
        (Raw, IsTime) = (0m, false);
        Name = string.Empty;
        Actual = 0m;
        Target = 0m;
        PercentComplete = 0;
        PeriodLabel = string.Empty;
        DaysLeft = null;
        IsDone = false;
        Progress = string.Empty;
        Remaining = string.Empty;
    }

    /// <param name="start">Il giorno da cui l'abitudine ha una storia; senza, quello in cui è stata creata.</param>
    public async Task LoadAsync(HabitNode node, DayBoundary day, DateOnly? start = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        var goal = await goals.GetActiveAsync(node.Id, ct).ConfigureAwait(true);
        if (goal is null or { TargetValue: <= 0m })   // un traguardo di zero lo creava la vecchia Configura da un nome solo
        {
            Clear();
            return;
        }

        IsEmpty = false;
        Active = goal;
        Name = goal.Name == node.Name ? string.Empty : goal.Name;   // il nome dell'abitudine sta già in testa
        Target = goal.TargetValue;
        var (from, to) = GoalWindow.Of(goal, start ?? day.DayOf(node.CreatedAt), day.Today(clock));
        DaysLeft = ResolveDaysLeft(goal, day, clock);
        PeriodLabel = ResolveLabel(goal);

        // B11: la finestra deve pescare esattamente cio' che il confine poi bucketizza in [from, to].
        // RangeOf e' semiaperta, il filtro del servizio e' inclusivo al millisecondo.
        var (fromUtc, toExclusive) = day.RangeOf(from, to);
        var toUtc = toExclusive == DateTimeOffset.MaxValue ? toExclusive : toExclusive.AddMilliseconds(-1);
        var list = await completions.ListByHabitAsync(node.Id, fromUtc, toUtc, take: null, ct).ConfigureAwait(true);

        string done, target;
        if (goal.MetricDefinitionId is { } metricId)
        {
            var raw = list.SelectMany(c => c.Values)
                          .Where(v => v.MetricDefinitionId == metricId)
                          .Sum(v => v.ValueDecimal ?? (decimal?)v.ValueInteger ?? (decimal?)v.ValueSeconds ?? 0m);
            // A duration metric stores value_seconds, but the target was typed in the metric's unit —
            // compare like with like, or a 2-minute actual reads as 120 against a target of 4.
            var metric = (await metrics.ListByHabitAsync(node.Id, ct).ConfigureAwait(true)).FirstOrDefault(m => m.Id == metricId);
            var unit = metric?.UnitOfMeasureId is { } uid ? (await refData.ListUnitsAsync(ct).ConfigureAwait(true)).FirstOrDefault(u => u.Id == uid) : null;
            var isTime = metric?.Type == MetricType.Seconds;
            (Raw, IsTime) = (raw, isTime);
            Actual = SecondsDisplay.ConvertTotal(raw, isTime, unit?.Code);
            var secondsInUnit = isTime ? 1m / (SecondsDisplay.ConvertToUnit(1, unit?.Code) ?? 1m) : 0m;
            (done, target) = isTime
                ? (AmountText.Span((long)raw), AmountText.Span((long)Math.Round(Target * secondsInUnit, MidpointRounding.AwayFromZero)))
                : (AmountText.Number(raw, 2), Templates.UnitLabel.WithValue(AmountText.Number(Target, 2), unit is null ? null : Templates.UnitLabel.For(unit)));
        }
        else
        {
            Actual = list.Count;
            (Raw, IsTime) = (list.Count, false);
            (done, target) = (AmountText.Number(Actual), Target == 1 ? Strings.Count_Times_One : Format(Strings.Count_Times_Many, AmountText.Number(Target)));
        }

        PercentComplete = Target == 0 ? 0 : (double)(Actual / Target);
        IsDone = Actual >= Target && Target > 0;
        Progress = Format(Strings.ExportDoc_Fact_GoalOf, done, target);
        Remaining = IsDone ? Strings.Detail_GoalCard_Done
            : goal is not { PeriodType: GoalPeriodType.Fixed, PeriodEnd: { } end } ? string.Empty
            : (end.DayNumber - day.Today(clock).DayNumber) switch
            {
                < 0 => Strings.Detail_GoalCard_Over,
                0 => Strings.Detail_GoalCard_LastDay,
                1 => Strings.Detail_GoalCard_DaysLeft_One,
                var left => Format(Strings.Detail_GoalCard_DaysLeft, left),
            };
    }

    private static int? ResolveDaysLeft(Goal goal, DayBoundary day, IClock clock)
    {
        if (goal.PeriodType != GoalPeriodType.Fixed || goal.PeriodEnd is null) return null;
        var today = day.Today(clock);
        var d = goal.PeriodEnd.Value.DayNumber - today.DayNumber;
        return d > 0 ? d : null;
    }

    private static string ResolveLabel(Goal goal) => goal switch
    {
        { PeriodType: GoalPeriodType.Fixed, PeriodStart: { } start, PeriodEnd: { } end } => DayText.Range(start, end),
        { PeriodType: GoalPeriodType.Rolling, RollingDays: null or 1 } => Strings.History_Period_Today,
        { PeriodType: GoalPeriodType.Rolling } => Format(Strings.Detail_GoalCard_Period_LastNDays, goal.RollingDays),
        _ => Strings.Detail_GoalCard_Period_AllTime,
    };

#pragma warning disable CA1863 // CompositeFormat caching not worth complexity for low-frequency UI string
    private static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);
#pragma warning restore CA1863
}
