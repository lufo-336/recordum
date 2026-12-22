using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Core.Tests.Time;

/// <summary>I giorni liberi di un'astinenza: dentro un periodo, tranne quello in cui è finito.</summary>
public sealed class FreeDaysTests
{
    private static readonly DayBoundary Day = new(TimeZoneInfo.Utc, new TimeOnly(4, 0));

    private static AbstinencePeriod Period(DateTime start, DateTime? end) => new()
    {
        StartedAtMs = new DateTimeOffset(start, TimeSpan.Zero).ToUnixTimeMilliseconds(),
        EndedAtMs = end is { } e ? new DateTimeOffset(e, TimeSpan.Zero).ToUnixTimeMilliseconds() : null,
    };

    private static int[] December(IEnumerable<AbstinencePeriod> periods, int from, int to)
        => [.. FreeDays.Between(periods, Day, new DateOnly(2026, 12, from), new DateOnly(2026, 12, to)).Order().Select(d => d.Day)];

    [Fact]
    public void The_day_of_the_relapse_is_not_free()
        => December([Period(new(2026, 12, 3, 9, 0, 0), new DateTime(2026, 12, 6, 20, 0, 0))], 1, 10).Should().Equal(3, 4, 5);

    [Fact]
    public void An_open_period_goes_on_to_the_end_of_the_window()
        => December([Period(new(2026, 11, 20, 9, 0, 0), null)], 1, 4).Should().Equal(1, 2, 3, 4);

    [Fact]
    public void Starting_again_the_same_day_does_not_make_it_free()
        => December([Period(new(2026, 12, 1, 9, 0, 0), new DateTime(2026, 12, 3, 10, 0, 0)), Period(new(2026, 12, 3, 18, 0, 0), null)], 1, 5).Should().Equal(1, 2, 4, 5);

    [Fact]
    public void The_day_changes_when_the_habit_says()
        // Ricaduta alle 2 di notte con la giornata che comincia alle 4: è ancora il giorno prima.
        => December([Period(new(2026, 12, 1, 9, 0, 0), new DateTime(2026, 12, 4, 2, 0, 0))], 1, 5).Should().Equal(1, 2);

    [Fact]
    public void A_period_of_no_length_is_a_repair_not_a_relapse()
        => December([Period(new(2026, 12, 1, 9, 0, 0), null), Period(new(2026, 12, 3, 10, 0, 0), new DateTime(2026, 12, 3, 10, 0, 0))], 1, 4).Should().Equal(1, 2, 3, 4);
}
