using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Core.Tests.Services;

/// <summary>Quando un giorno vale per l'obiettivo di un gruppo: quali abitudini contano e quante ne servono.</summary>
public sealed class GroupGoalRuleTests
{
    private static readonly DateOnly Day = new(2026, 12, 9);
    private static readonly Guid Water = Guid.NewGuid(), Reading = Guid.NewGuid(), Run = Guid.NewGuid(), Yoga = Guid.NewGuid(), Walk = Guid.NewGuid();

    private static GroupChildHistory Habit(Guid id, bool planned, bool done, bool free = false, DateOnly? starts = null)
    {
        ImmutableHashSet<DateOnly> On(bool yes) => yes ? [Day] : [];
        return new(id, "x", "#112233", HabitType.Action, 0, starts ?? Day.AddDays(-30), On(planned), On(done), free);
    }

    /// <summary>Acqua, lettura e corsa previste, lo yoga oggi no; fatte come dice il test.</summary>
    private static GroupChildHistory[] Day4(bool water = false, bool reading = false, bool run = false, bool yoga = false) =>
        [Habit(Water, true, water), Habit(Reading, true, reading), Habit(Run, true, run), Habit(Yoga, false, yoga)];

    private static Goal Goal(int? required = null, params Guid[] counted) => new()
    {
        TargetValue = 1, PeriodType = GoalPeriodType.Rolling, RollingDays = 1, RequiredCount = required,
        CountedHabitsJson = counted.Length == 0 ? null : GroupGoalRule.WriteHabits(counted),
    };

    private static GroupGoalDay On(Goal goal, params GroupChildHistory[] habits) => GroupGoalRule.Of(goal, habits).On(Day);

    [Fact]
    public void Without_choices_the_day_needs_every_planned_habit()
    {
        On(Goal(), Day4(water: true, reading: true, run: true)).Should().Be(new GroupGoalDay(3, 3));
        On(Goal(), Day4(water: true, reading: true, run: true)).Met.Should().BeTrue();
        // Lo yoga fatto fuori programma non ripaga la corsa saltata.
        var day = On(Goal(), Day4(water: true, reading: true, yoga: true));
        (day.Done, day.Needed, day.Met, day.Counts).Should().Be((2, 3, false, true));
    }

    [Fact]
    public void Only_the_chosen_habits_count()
    {
        var goal = Goal(null, Water, Reading);
        On(goal, Day4(water: true, reading: true)).Should().Be(new GroupGoalDay(2, 2));
        On(goal, Day4(water: true, run: true, yoga: true)).Should().Be(new GroupGoalDay(1, 2), "corsa e yoga non sono state scelte");
    }

    [Fact]
    public void At_least_two_of_three_is_enough_whichever_they_are()
    {
        On(Goal(2), Day4(water: true, run: true)).Met.Should().BeTrue();
        On(Goal(2), Day4(run: true)).Should().Be(new GroupGoalDay(1, 2));
        On(Goal(2), Day4(water: true, reading: true, run: true)).Should().Be(new GroupGoalDay(3, 2), "farne di più si vede");
        On(Goal(2), Day4(water: true, yoga: true)).Met.Should().BeTrue("fatta fuori programma è fatta lo stesso");
    }

    [Fact]
    public void Choice_and_quantity_go_together()
    {
        var goal = Goal(1, Reading, Run);
        On(goal, Day4(water: true)).Should().Be(new GroupGoalDay(0, 1));
        On(goal, Day4(run: true)).Met.Should().BeTrue();
    }

    [Fact]
    public void On_a_lighter_day_the_planned_ones_are_enough()
    {
        // «Almeno 4 di 4» e «tutte» devono dire la stessa cosa: oggi ne sono previste tre.
        On(Goal(4), Day4(water: true, reading: true, run: true)).Should().Be(new GroupGoalDay(3, 3));
        On(Goal(4), Day4(water: true, reading: true)).Met.Should().BeFalse();
    }

    [Fact]
    public void A_day_with_nothing_planned_is_neither_kept_nor_missed()
    {
        var rest = new[] { Habit(Water, false, false), Habit(Run, false, false) };
        On(Goal(), rest).Should().Be(new GroupGoalDay(0, 0));
        On(Goal(2), rest).Counts.Should().BeFalse();
        On(Goal(), rest).Met.Should().BeFalse("niente da fare non è un giorno riuscito");

        On(Goal(2), Habit(Water, false, true), Habit(Run, false, false)).Counts.Should().BeFalse("una sola fuori programma non arriva a due");
        On(Goal(2), Habit(Water, false, true), Habit(Run, false, true)).Should().Be(new GroupGoalDay(2, 2));
    }

    [Fact]
    public void A_habit_without_a_plan_counts_only_when_it_is_chosen()
    {
        var walk = Habit(Walk, false, false, free: true);
        On(Goal(), Habit(Water, true, true), walk).Should().Be(new GroupGoalDay(1, 1), "in «x di y» una libera non c'è");
        On(Goal(null, Water, Walk), Habit(Water, true, true), walk).Should().Be(new GroupGoalDay(1, 2));
        On(Goal(1, Walk), walk with { Done = [Day] }).Met.Should().BeTrue();
        On(Goal(null, Walk), walk with { StartsOn = Day.AddDays(1) }).Counts.Should().BeFalse("quel giorno non esisteva ancora");
    }

    [Fact]
    public void In_a_group_of_habits_without_a_plan_they_all_count()
    {
        var (a, b) = (Habit(Walk, false, true, free: true), Habit(Yoga, false, false, free: true));
        On(Goal(), a, b).Should().Be(new GroupGoalDay(1, 2));
        On(Goal(1), a, b).Met.Should().BeTrue();
        GroupGoalRule.Whole([a, b]).On(Day).Counts.Should().BeFalse("il giorno completo del gruppo parla solo di ciò che è previsto");
    }

    [Fact]
    public void Choices_that_left_the_group_are_ignored_and_never_become_all_of_them()
    {
        On(Goal(2, Water, Guid.NewGuid()), Day4(water: true)).Should().Be(new GroupGoalDay(1, 1), "delle due scelte ne resta una");
        var gone = GroupGoalRule.Of(Goal(null, Guid.NewGuid()), Day4(water: true, reading: true, run: true));
        gone.Counted.Should().BeEmpty();
        gone.On(Day).Counts.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void A_senseless_quantity_reads_as_all_of_them(int required)
        => On(Goal(required), Day4(water: true)).Should().Be(new GroupGoalDay(1, 3));

    [Fact]
    public void The_chosen_habits_go_to_the_database_and_back()
    {
        GroupGoalRule.ReadHabits(GroupGoalRule.WriteHabits([Water, Run])).Should().Equal(Water, Run);
        GroupGoalRule.WriteHabits(null).Should().BeNull();
        GroupGoalRule.ReadHabits(null).Should().BeNull("nessuna scelta = tutte");
        GroupGoalRule.ReadHabits("  ").Should().BeNull();
        GroupGoalRule.ReadHabits("non è json").Should().BeNull("un file scritto male da altri non deve fermare la schermata");
        GroupGoalRule.ReadHabits("[]").Should().BeEmpty();
    }
}
