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

    private static int[] WeeklyDays(int target, int from, int to, HashSet<DateOnly> done, DateOnly? start = null)
        => [.. ScheduleAdherence.WeeklyDays(target, start ?? Born, new DateOnly(2026, 12, from), new DateOnly(2026, 12, to), done).Select(d => d.Day)];

    [Fact]
    public void In_days_three_times_a_week_is_the_days_it_was_done_and_those_it_was_lost()
    {
        // Tre su tre: gli altri quattro giorni non chiedevano niente.
        WeeklyDays(3, 7, 13, December(7, 9, 11)).Should().Equal(7, 9, 11);
        // Due su tre: la terza è persa domenica, quando non c'è più un giorno per farla.
        WeeklyDays(3, 7, 13, December(7, 9)).Should().Equal(7, 9, 13);
        // Nessuna: tre perse, da venerdì in poi.
        WeeklyDays(3, 7, 13, []).Should().Equal(11, 12, 13);
        // Una in più è comunque un giorno in cui l'ha fatta.
        WeeklyDays(3, 7, 13, December(7, 8, 9, 10)).Should().Equal(7, 8, 9, 10);
    }

    [Fact]
    public void A_day_that_is_over_does_not_change_its_mind()
    {
        // A metà settimana non è perso niente, e ciò che si è perso venerdì resta di venerdì.
        WeeklyDays(3, 7, 9, []).Should().BeEmpty();
        WeeklyDays(3, 7, 11, []).Should().Equal(11);
        WeeklyDays(3, 7, 13, December(12, 13)).Should().Equal(11, 12, 13);
    }

    [Fact]
    public void A_window_that_opens_midweek_knows_what_was_done_before()
        => WeeklyDays(3, 10, 13, December(7, 8, 9)).Should().BeEmpty();

    [Fact]
    public void The_week_a_habit_is_born_asks_for_its_part()
        // Nata giovedì 10: quattro giorni su sette di «3 volte» → 2, non 3.
        => WeeklyDays(3, 7, 13, December(10), new DateOnly(2026, 12, 10)).Should().Equal(10, 13);

    /// <summary>«Tre volte a settimana» creata di sabato: in due giorni tre volte non ci stanno, e chiederne una lo stesso
    /// giorno faceva leggere 0%, poi 50%, e lunedì 100% senza che nessuno avesse fatto altro.</summary>
    [Fact]
    public void The_week_a_habit_is_born_asks_for_its_part_from_the_first_day()
    {
        var rules = Rules(ScheduleType.WeeklyX, 3) with { HabitCreatedDate = new DateOnly(2026, 12, 12) };
        DateOnly saturday = new(2026, 12, 12), sunday = new(2026, 12, 13), monday = new(2026, 12, 14);

        Between(rules, 7, 12, [], saturday).Should().Be((0, 0));
        Between(rules, 7, 12, December(12), saturday).Should().Be((1, 1));
        Between(rules, 7, 13, December(12), sunday).Should().Be((1, 1));
        Between(rules, 7, 14, December(12), monday).Should().Be((1, 1));
        Between(rules, 7, 14, [], monday).Should().Be((1, 0), "la sua parte, una volta, non è stata fatta");
        Between(rules, 7, 13, December(12, 13), sunday).Should().Be((2, 2), "farne di più non toglie niente");
    }

    [Fact]
    public void The_days_and_the_count_tell_the_same_story()
    {
        var random = new Random(20261222);
        for (var i = 0; i < 800; i++)
        {
            var target = random.Next(1, 9);
            var today = new DateOnly(2026, 12, 7).AddDays(random.Next(0, 21));
            var born = i % 2 == 0 ? Born : new DateOnly(2026, 12, 7).AddDays(random.Next(0, today.DayNumber - new DateOnly(2026, 12, 7).DayNumber + 1));
            var done = Enumerable.Range(0, 21).Select(d => new DateOnly(2026, 12, 7).AddDays(d)).Where(d => d >= born && d <= today && random.Next(3) == 0).ToHashSet();
            var days = ScheduleAdherence.WeeklyDays(target, born, new DateOnly(2026, 12, 7), today, done).Where(d => d != today || done.Contains(d)).ToList();
            var rules = Rules(ScheduleType.WeeklyX, target) with { HabitCreatedDate = born };
            var (expected, hit) = ScheduleAdherence.Between(new Evaluator(), rules, new DateOnly(2026, 12, 7), today, done, today)!.Value;
            days.Count(d => !done.Contains(d)).Should().Be(expected - hit, "{0} volte, nata il {1}, fino al {2}: {3}", target, born, today, string.Join(' ', done.Select(d => d.Day)));
        }
    }
}
