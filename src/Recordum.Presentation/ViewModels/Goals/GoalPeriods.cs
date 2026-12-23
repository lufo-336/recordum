using Recordum.Core.Enums;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.ViewModels.Goals;

/// <summary>Il periodo di un obiettivo come lo si sceglie. Il dominio dice «finestra mobile di un giorno», chi usa l'app «ogni giorno».</summary>
public enum GoalPeriodChoice { EachDay, LastDays, Dates, AllTime }

/// <summary>Dalla scelta al dominio e ritorno: una regola sola per il creatore e per Configura.</summary>
public static class GoalPeriods
{
    /// <summary>«Negli ultimi giorni» nasce già completo: una settimana.</summary>
    public const int DefaultWindow = 7;

    public static (GoalPeriodType Type, int? RollingDays) Write(GoalPeriodChoice period, int? days) => period switch
    {
        GoalPeriodChoice.EachDay => (GoalPeriodType.Rolling, 1),
        GoalPeriodChoice.LastDays => (GoalPeriodType.Rolling, days),
        GoalPeriodChoice.Dates => (GoalPeriodType.Fixed, null),
        _ => (GoalPeriodType.Open, null),
    };

    public static GoalPeriodChoice Read(GoalPeriodType type, int? rollingDays) => type switch
    {
        GoalPeriodType.Rolling => rollingDays == 1 ? GoalPeriodChoice.EachDay : GoalPeriodChoice.LastDays,
        GoalPeriodType.Fixed => GoalPeriodChoice.Dates,
        _ => GoalPeriodChoice.AllTime,
    };

    public static string Label(GoalPeriodChoice period) => period switch
    {
        GoalPeriodChoice.EachDay => Strings.Editor_GoalPeriod_EachDay,
        GoalPeriodChoice.LastDays => Strings.Editor_GoalPeriod_LastDays,
        GoalPeriodChoice.Dates => Strings.Editor_GoalPeriod_Dates,
        GoalPeriodChoice.AllTime => Strings.Detail_GoalCard_Period_AllTime,
        _ => string.Empty,
    };
}
