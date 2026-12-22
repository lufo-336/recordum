using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Core.Tests.Time;

public sealed class GoalWindowTests
{
    private static readonly DateOnly Start = new(2026, 3, 1);
    private static readonly DateOnly Today = new(2026, 12, 22);

    [Fact]
    public void Rolling_is_the_last_days_today_included()
        => GoalWindow.Of(new Goal { PeriodType = GoalPeriodType.Rolling, RollingDays = 7 }, Start, Today).Should().Be((new DateOnly(2026, 12, 16), Today));

    [Fact]
    public void Open_runs_since_the_habit_began()
        => GoalWindow.Of(new Goal { PeriodType = GoalPeriodType.Open }, Start, Today).Should().Be((Start, Today));

    [Fact]
    public void Fixed_is_its_own_period_and_never_goes_past_today()
    {
        var goal = new Goal { PeriodType = GoalPeriodType.Fixed, PeriodStart = new DateOnly(2026, 12, 1), PeriodEnd = new DateOnly(2026, 12, 31) };
        GoalWindow.Of(goal, Start, Today).Should().Be((new DateOnly(2026, 12, 1), Today));
        goal.PeriodEnd = new DateOnly(2026, 12, 10);
        GoalWindow.Of(goal, Start, Today).Should().Be((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 10)));
    }
}
