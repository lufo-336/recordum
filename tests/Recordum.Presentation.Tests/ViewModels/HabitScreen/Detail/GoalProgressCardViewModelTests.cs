using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Detail;

[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class GoalProgressCardViewModelTests
{
    private static HabitNode Habit(HabitType t = HabitType.Counter) => new()
    {
        Id = Guid.NewGuid(),
        Name = "h",
        NodeType = NodeType.Habit,
        HabitType = t,
        CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    private static void SeedActiveGoal(FakeGoalService goals, Guid habitId, Goal g)
    {
        g.Id = Guid.NewGuid();
        g.HabitNodeId = habitId;
        g.IsClosed = false;
        goals.Store[g.Id] = g;
    }

    private static void SeedCompletion(FakeCompletionService completions, Guid habitId, DateTimeOffset when)
    {
        var id = Guid.NewGuid();
        completions.Store[id] = new Completion
        {
            Id = id,
            HabitNodeId = habitId,
            CompletedAt = when.UtcDateTime,
            CompletedAtMs = when.ToUnixTimeMilliseconds(),
            IsRetroactive = false,
        };
    }

    [Fact]
    public async Task Without_a_goal_the_card_is_empty()
    {
        var vm = new GoalProgressCardViewModel(
            new FakeGoalService(),
            new FakeMetricDefinitionService(),
            new FakeReferenceData(),
            new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero)));

        await vm.LoadAsync(Habit(), DayBoundary.Utc);

        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task Rolling_30_uses_count_when_metric_null()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit(HabitType.Action);
        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal
        {
            TargetValue = 10m,
            PeriodType = GoalPeriodType.Rolling,
            RollingDays = 30,
            ElementId = null,
            Name = "G",
        });
        var completions = new FakeCompletionService();
        goals.Records = completions;
        for (int i = 0; i < 4; i++)
        {
            SeedCompletion(completions, habit.Id, clock.UtcNow.AddDays(-i));
        }

        var vm = new GoalProgressCardViewModel(goals, new FakeMetricDefinitionService(), new FakeReferenceData(), clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.False(vm.IsEmpty);
        Assert.Equal(10m, vm.Target);
        Assert.Equal(4m, vm.Actual);
        Assert.InRange(vm.PercentComplete, 0.39, 0.41);
        Assert.Null(vm.DaysLeft);
    }

    /// <summary>I libri letti prima di creare l'abitudine, segnati dopo: «In tutto» e l'export li contavano, l'obiettivo no.</summary>
    [Fact]
    public async Task Since_always_starts_from_the_first_record_even_if_it_comes_before_the_habit()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit();   // creata il primo gennaio
        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal { TargetValue = 12m, PeriodType = GoalPeriodType.Open, Name = "G" });
        var completions = new FakeCompletionService();
        goals.Records = completions;
        SeedCompletion(completions, habit.Id, new DateTimeOffset(2025, 11, 3, 12, 0, 0, TimeSpan.Zero));
        SeedCompletion(completions, habit.Id, new DateTimeOffset(2026, 2, 3, 12, 0, 0, TimeSpan.Zero));

        var vm = new GoalProgressCardViewModel(goals, new FakeMetricDefinitionService(), new FakeReferenceData(), clock);
        await vm.LoadAsync(habit, DayBoundary.Utc, new DateOnly(2025, 11, 3));

        Assert.Equal(2m, vm.Actual);
    }

    [Fact]
    public async Task Fixed_period_computes_days_left_when_PeriodEnd_in_future()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit();
        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal
        {
            TargetValue = 30m,
            PeriodType = GoalPeriodType.Fixed,
            PeriodStart = new DateOnly(2026, 5, 1),
            PeriodEnd = new DateOnly(2026, 5, 31),
            Name = "G",
        });

        var vm = new GoalProgressCardViewModel(goals, new FakeMetricDefinitionService(), new FakeReferenceData(), clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.Equal(9, vm.DaysLeft);
    }

    /// <summary>Seeds a duration (Seconds) metric on the habit plus a goal bound to it, and two
    /// completions carrying <paramref name="secondsA"/> / <paramref name="secondsB"/>.</summary>
    private static (FakeGoalService goals, FakeCompletionService completions, FakeMetricDefinitionService metrics)
        SeedDurationGoal(HabitNode habit, DateTimeOffset when, decimal target, Guid? unitId, int secondsA, int secondsB)
    {
        var metrics = new FakeMetricDefinitionService();
        var metric = new MetricDefinition
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habit.Id,
            Name = "Tempo",
            Type = MetricType.Seconds,
            UnitOfMeasureId = unitId,
        };
        metrics.Store[metric.Id] = metric;

        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal
        {
            TargetValue = target,
            PeriodType = GoalPeriodType.Open,
            ElementId = metric.Id,
            Name = "G",
        });

        var completions = new FakeCompletionService();
        foreach (var secs in new[] { secondsA, secondsB })
        {
            var id = Guid.NewGuid();
            completions.Store[id] = new Completion
            {
                Id = id,
                HabitNodeId = habit.Id,
                CompletedAt = when.UtcDateTime,
                CompletedAtMs = when.ToUnixTimeMilliseconds(),
                Values = [new CompletionValue { MetricDefinitionId = metric.Id, ValueSeconds = secs }],
            };
        }
        goals.Records = completions;
        return (goals, completions, metrics);
    }

    [Fact]
    public async Task Duration_goal_actual_is_expressed_in_the_metric_unit()
    {
        // 90s + 30s = 120s on a "minutes" metric is 2 minutes against a 4-minute target — not 120.
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit();
        var refData = new FakeReferenceData();
        var minutes = refData.Units.Single(u => u.Code == "minutes").Id;
        var (goals, _, metrics) = SeedDurationGoal(habit, clock.UtcNow, target: 4m, minutes, 90, 30);

        var vm = new GoalProgressCardViewModel(goals, metrics, refData, clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.Equal(2m, vm.Actual);
        Assert.Equal(0.5, vm.PercentComplete, 3);
        Assert.False(vm.IsDone);
    }

    [Fact]
    public async Task Duration_goal_without_a_time_unit_keeps_the_raw_second_count()
    {
        // A "+ Tempo" field ships with no unit: the target was typed in seconds, so the actual stays seconds.
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit();
        var (goals, _, metrics) = SeedDurationGoal(habit, clock.UtcNow, target: 300m, unitId: null, 90, 30);

        var vm = new GoalProgressCardViewModel(goals, metrics, new FakeReferenceData(), clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.Equal(120m, vm.Actual);
    }

    [Fact]
    public async Task Non_duration_goal_is_not_converted_even_on_a_time_unit()
    {
        // A Decimal metric already stores minutes; converting it would divide a correct total by 60.
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit();
        var refData = new FakeReferenceData();
        var metrics = new FakeMetricDefinitionService();
        var metric = new MetricDefinition
        {
            Id = Guid.NewGuid(),
            HabitNodeId = habit.Id,
            Name = "Minuti",
            Type = MetricType.Decimal,
            UnitOfMeasureId = refData.Units.Single(u => u.Code == "minutes").Id,
        };
        metrics.Store[metric.Id] = metric;
        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal
        {
            TargetValue = 200m,
            PeriodType = GoalPeriodType.Open,
            ElementId = metric.Id,
            Name = "G",
        });
        var completions = new FakeCompletionService();
        goals.Records = completions;
        var id = Guid.NewGuid();
        completions.Store[id] = new Completion
        {
            Id = id,
            HabitNodeId = habit.Id,
            CompletedAt = clock.UtcNow.UtcDateTime,
            CompletedAtMs = clock.UtcNow.ToUnixTimeMilliseconds(),
            Values = [new CompletionValue { MetricDefinitionId = metric.Id, ValueDecimal = 120m }],
        };

        var vm = new GoalProgressCardViewModel(goals, metrics, refData, clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.Equal(120m, vm.Actual);
    }

    [Fact]
    public async Task IsDone_true_when_actual_meets_or_exceeds_target()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 0, 0, 0, TimeSpan.Zero));
        var habit = Habit(HabitType.Action);
        var goals = new FakeGoalService();
        SeedActiveGoal(goals, habit.Id, new Goal { TargetValue = 1m, PeriodType = GoalPeriodType.Open, Name = "G" });
        var completions = new FakeCompletionService();
        goals.Records = completions;
        SeedCompletion(completions, habit.Id, clock.UtcNow);

        var vm = new GoalProgressCardViewModel(goals, new FakeMetricDefinitionService(), new FakeReferenceData(), clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);

        Assert.True(vm.IsDone);
    }

    // ---- come si legge ----

    private static async Task<GoalProgressCardViewModel> ReadAsync(Goal goal, MetricType type = MetricType.Decimal, string? unit = null, params CompletionValue[] values)
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 22, 12, 0, 0, TimeSpan.Zero));
        var (habit, refData, metrics, completions, goals) = (Habit(), new FakeReferenceData(), new FakeMetricDefinitionService(), new FakeCompletionService(), new FakeGoalService());
        refData.Units.Clear();
        refData.Units.AddRange(Recordum.Data.SeedData.UnitOfMeasureSeed.All);
        if (unit is not null)
        {
            var metric = new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = habit.Id, Name = "m", Type = type, UnitOfMeasureId = refData.Units.Single(u => u.Code == unit).Id };
            metrics.Store[metric.Id] = metric;
            goal.ElementId = metric.Id;
            foreach (var v in values) v.MetricDefinitionId = metric.Id;
        }
        SeedActiveGoal(goals, habit.Id, goal);
        goals.Records = completions;
        foreach (var v in values)
        {
            SeedCompletion(completions, habit.Id, clock.UtcNow);
            completions.Store.Values.Last().Values = [v];
        }
        var vm = new GoalProgressCardViewModel(goals, metrics, refData, clock);
        await vm.LoadAsync(habit, DayBoundary.Utc);
        return vm;
    }

    [Fact]
    public async Task The_progress_is_a_sentence_with_the_unit_once()
    {
        using var _ = new CultureScope("it-IT");
        var open = () => new Goal { TargetValue = 8, PeriodType = GoalPeriodType.Open };
        Assert.Equal("5,5 di 8 km", (await ReadAsync(open(), unit: "km", values: [new() { ValueDecimal = 3m }, new() { ValueDecimal = 2.5m }])).Progress);
        Assert.Equal("1 h 30 min di 8 h", (await ReadAsync(open(), MetricType.Seconds, "hours", new CompletionValue { ValueSeconds = 5400 })).Progress);
        Assert.Equal("2 di 8 volte", (await ReadAsync(open(), values: [new(), new()])).Progress);
        Assert.Equal("0 di 1 volta", (await ReadAsync(new Goal { TargetValue = 1, PeriodType = GoalPeriodType.Open })).Progress);
    }

    [Fact]
    public async Task The_period_and_what_is_left_of_it()
    {
        using var _ = new CultureScope("it-IT");
        static Goal Fixed(int start, int end) => new() { TargetValue = 8, PeriodType = GoalPeriodType.Fixed, PeriodStart = new DateOnly(2026, 5, start), PeriodEnd = new DateOnly(2026, 5, end) };
        async Task<(string, string)> Read(Goal g) { var vm = await ReadAsync(g); return (vm.PeriodLabel, vm.Remaining); }
        Assert.Equal(("1–31 mag 2026", "Mancano 9 giorni"), await Read(Fixed(1, 31)));
        Assert.Equal(("1–23 mag 2026", "Manca 1 giorno"), await Read(Fixed(1, 23)));
        Assert.Equal(("1–22 mag 2026", "Ultimo giorno"), await Read(Fixed(1, 22)));
        Assert.Equal(("1–20 mag 2026", "Finito"), await Read(Fixed(1, 20)));
        Assert.Equal(("Oggi", ""), await Read(new Goal { TargetValue = 8, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 }));
        Assert.Equal(("Ultimi 7 giorni", ""), await Read(new Goal { TargetValue = 8, PeriodType = GoalPeriodType.Rolling, RollingDays = 7 }));
        Assert.Equal(("Da sempre", ""), await Read(new Goal { TargetValue = 8, PeriodType = GoalPeriodType.Open }));
        Assert.Equal("Raggiunto", (await ReadAsync(new Goal { TargetValue = 1, PeriodType = GoalPeriodType.Open }, values: new CompletionValue())).Remaining);
    }
}
