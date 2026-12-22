using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

/// <summary>Quanti giorni il programma chiedeva e quanti ne sono stati fatti. Settimane dal lunedì; il 7 dicembre 2026 lo è.</summary>
public sealed class ScheduleAdherenceTests
{
    private static readonly DateOnly Born = new(2026, 11, 2);
    private static readonly DateOnly Later = new(2027, 1, 31);

    /// <summary>Il programma vero sta in Data; qui bastano «ogni giorno» e «lun/mer/ven».</summary>
    private sealed class Evaluator : IScheduleEvaluator
    {
        public bool IsScheduled(DateOnly forDate, ScheduledRules rules) => forDate >= rules.HabitCreatedDate && (rules.Type != ScheduleType.SpecificDays
            || forDate.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday);
    }

    private static ScheduledRules Rules(ScheduleType type, int? weekly = null) => new(type, null, weekly, null, null, Born);

    private static HashSet<DateOnly> December(params int[] days) => [.. days.Select(d => new DateOnly(2026, 12, d))];

    private static (int Expected, int Done)? Between(ScheduledRules rules, int from, int to, HashSet<DateOnly> done, DateOnly? today = null)
        => ScheduleAdherence.Between(new Evaluator(), rules, new DateOnly(2026, 12, from), new DateOnly(2026, 12, to), done, today ?? Later);

    [Fact]
    public void Every_day_asks_for_every_day()
        => Between(Rules(ScheduleType.Daily), 7, 13, December(7, 8, 13)).Should().Be((7, 3));

    [Fact]
    public void Chosen_days_ask_only_for_those_and_an_extra_day_is_not_one()
        => Between(Rules(ScheduleType.SpecificDays), 7, 13, December(7, 8, 11)).Should().Be((3, 2));

    [Fact]
    public void Three_times_a_week_does_not_ask_for_seven()
        // Tre volte la settimana, fatte: prima contava come «6 giorni su 14».
        => Between(Rules(ScheduleType.WeeklyX, 3), 7, 20, December(7, 9, 11, 14, 15, 16)).Should().Be((6, 6));

    [Fact]
    public void Four_times_in_a_week_of_three_do_not_make_up_for_the_next()
        => Between(Rules(ScheduleType.WeeklyX, 3), 7, 20, December(7, 8, 9, 10, 14)).Should().Be((6, 4));

    [Fact]
    public void A_week_cut_by_the_window_asks_for_its_part()
        // Da giovedì 10 a domenica 13: 4 giorni su 7 di «3 volte» → 2.
        => Between(Rules(ScheduleType.WeeklyX, 3), 10, 13, December(10)).Should().Be((2, 1));

    [Fact]
    public void The_current_week_asks_only_for_what_can_no_longer_be_done()
    {
        // Mercoledì 9, una volta fatta: ne restano due e quattro giorni per farle (oggi compreso cinque).
        var wednesday = new DateOnly(2026, 12, 9);
        Between(Rules(ScheduleType.WeeklyX, 3), 7, 9, December(7), wednesday).Should().Be((1, 1));
        // Sabato 12, una volta fatta: sabato e domenica bastano ancora. Domenica 13 no: una è persa.
        Between(Rules(ScheduleType.WeeklyX, 3), 7, 12, December(7), new DateOnly(2026, 12, 12)).Should().Be((1, 1));
        Between(Rules(ScheduleType.WeeklyX, 3), 7, 13, December(7), new DateOnly(2026, 12, 13)).Should().Be((2, 1));
    }

    [Fact]
    public void Today_counts_only_once_it_is_done()
    {
        var today = new DateOnly(2026, 12, 9);
        Between(Rules(ScheduleType.Daily), 7, 9, December(7, 8), today).Should().Be((2, 2));
        Between(Rules(ScheduleType.Daily), 7, 9, December(7, 8, 9), today).Should().Be((3, 3));
    }

    [Fact]
    public void Nothing_is_asked_before_the_habit_or_after_today()
    {
        var rules = Rules(ScheduleType.Daily) with { HabitCreatedDate = new DateOnly(2026, 12, 11) };
        Between(rules, 7, 20, December(11), new DateOnly(2026, 12, 12)).Should().Be((1, 1));
        Between(rules, 1, 5, []).Should().Be((0, 0));
    }

    [Fact]
    public void Without_a_schedule_there_is_nothing_to_compare_with()
        => Between(Rules(ScheduleType.Free), 7, 13, December(7)).Should().BeNull();

    [Fact]
    public void Seven_times_a_week_is_every_day()
        => Between(Rules(ScheduleType.WeeklyX, 7), 7, 13, December(7, 8)).Should().Be((7, 2));
}
