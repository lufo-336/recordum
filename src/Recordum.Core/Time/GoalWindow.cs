using Recordum.Core.Enums;
using Recordum.Core.Models;

namespace Recordum.Core.Time;

/// <summary>I giorni su cui si misura un obiettivo: il suo periodo fisso, gli ultimi N giorni, o tutto da quando
/// l'abitudine è cominciata. Mai oltre oggi.</summary>
public static class GoalWindow
{
    public static (DateOnly From, DateOnly To) Of(Goal goal, DateOnly habitStart, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return goal.PeriodType switch
        {
            GoalPeriodType.Fixed => (goal.PeriodStart ?? today, goal.PeriodEnd is { } end && end < today ? end : today),
            GoalPeriodType.Rolling => (today.AddDays(-((goal.RollingDays ?? 1) - 1)), today),
            _ => (habitStart, today),
        };
    }
}
