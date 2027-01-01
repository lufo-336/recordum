using Recordum.Core.Enums;
using HabitConfig = Recordum.Core.Bridge.HabitConfig;
using MetricDefinition = Recordum.Core.Bridge.MetricDefinition;

namespace Recordum.Core.Composition;

/// <summary>Unica regola del «contatore a sessioni» (TEL5-1): un contatore con cronometro integrato e nessuna metrica
/// <see cref="MetricType.Seconds"/> (le abitudini vecchie con un campo Tempo restano fuori). Con
/// <see cref="TimerMode.Stopwatch"/> o <see cref="TimerMode.Countdown"/> ammette campi aggiuntivi
/// (<see cref="FieldNature.Quantity"/>, <see cref="FieldNature.Scale"/>); col timer a intervalli
/// (<see cref="TimerMode.Session"/>) solo senza campi, come la riga ▶/■ dell'onda 5 — Workout log, che ha i campi, resta fuori.</summary>
public static class SessionCounterRules
{
    public static bool IsSessionCounter(
        HabitType? habitType,
        bool hasIntegratedTimer,
        TimerMode? timerMode,
        bool hasTimeMetric,
        bool hasAnyMetric) =>
        habitType == HabitType.Counter
        && hasIntegratedTimer
        && !hasTimeMetric
        && (timerMode is TimerMode.Stopwatch or TimerMode.Countdown
            || (timerMode is TimerMode.Session && !hasAnyMetric));

    public static bool IsSessionCounter(
        HabitType? habitType,
        HabitConfig? config,
        IEnumerable<MetricDefinition> metrics)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return config is not null && IsSessionCounter(
            habitType,
            config.HasIntegratedTimer,
            config.TimerMode,
            metrics.Any(m => m.Type == MetricType.Seconds),
            metrics.Any());
    }

    public static bool IsSessionCounter(
        HabitType? habitType,
        bool hasIntegratedTimer,
        TimerMode? timerMode,
        IEnumerable<MetricType> metricTypes)
    {
        ArgumentNullException.ThrowIfNull(metricTypes);
        return IsSessionCounter(
            habitType,
            hasIntegratedTimer,
            timerMode,
            metricTypes.Any(t => t == MetricType.Seconds),
            metricTypes.Any());
    }
}
