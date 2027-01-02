using FluentAssertions;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Today;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Today;

public class CounterTodayContentTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 15, 9, 0, 0, TimeSpan.Zero);

    private static (CounterTodayContent Sut, FakeCompletionService Completions, FakeMetricDefinitionService Metrics,
                    FakeReferenceData RefData, FakeGoalService Goals, HabitNode Node) NewSut()
    {
        var completions = new FakeCompletionService();
        var metrics = new FakeMetricDefinitionService();
        var refData = new FakeReferenceData();
        var goals = new FakeGoalService { Records = completions };
        var clock = new FakeClock(Now);
        var node = new HabitNode
        {
            Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "c",
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        return (new CounterTodayContent(completions, metrics, refData, goals, clock), completions, metrics, refData, goals, node);
    }

    [Fact]
    public async Task TodayTotal_sums_the_primary_metric_not_the_occurrences()
    {
        var (sut, completions, metrics, refData, _, node) = NewSut();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var litre = refData.Units[0];
        var metric = new MetricDefinition
        { Id = Guid.NewGuid(), HabitNodeId = node.Id, SortOrder = 0, UnitOfMeasureId = litre.Id, Name = "vol" };
        metrics.Store[metric.Id] = metric;
        // Two registrations today (1.5 + 0.5) → the magnitude would be 2 occurrences; the total must be 2.0 summed.
        completions.DailySumByKey[(node.Id, metric.Id)] = new List<DailyValue> { new(today, 2.0m) };
        completions.MagnitudeByHabit[node.Id] = new List<DailyMagnitude> { new(today, 5m) }; // decoy: differs from the sum

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.TodayTotal.Should().Be(2.0m);
        sut.UnitCode.Should().Be(litre.Code);
    }

    [Fact]
    public async Task Duration_metric_total_is_converted_to_the_metrics_unit_not_raw_seconds()
    {
        var (sut, completions, metrics, refData, _, node) = NewSut();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var minutes = refData.Units.Single(u => u.Code == "minutes");
        minutes.Symbol = "min";
        // A duration (Seconds) metric measured in "minutes": the stored sum is 90 SECONDS, which must
        // display as 1.5 minutes — not "90 minutes" (raw seconds + label, the pre-fix bug).
        var metric = new MetricDefinition
        { Id = Guid.NewGuid(), HabitNodeId = node.Id, SortOrder = 0, Type = MetricType.Seconds, UnitOfMeasureId = minutes.Id, Name = "Tempo" };
        metrics.Store[metric.Id] = metric;
        completions.DailySumByKey[(node.Id, metric.Id)] = new List<DailyValue> { new(today, 90m) };

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.TodayTotal.Should().Be(1.5m);
        sut.UnitCode.Should().Be("minutes");
        sut.UnitLabel.Should().Be("min", "accanto al totale si legge il simbolo, il codice resta per la logica");
    }

    [Fact]
    public async Task Duration_metric_without_a_unit_is_displayed_as_a_duration_not_as_raw_seconds()
    {
        var (sut, completions, metrics, _, _, node) = NewSut();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        // No UnitOfMeasureId: nothing to convert into, so the stored sum stays 720 raw seconds. The
        // records list already reads that as "12 min" — the total must agree (W23-VF2, TEL5-19).
        var metric = new MetricDefinition
        { Id = Guid.NewGuid(), HabitNodeId = node.Id, SortOrder = 0, Type = MetricType.Seconds, Name = "Tempo" };
        metrics.Store[metric.Id] = metric;
        completions.DailySumByKey[(node.Id, metric.Id)] = new List<DailyValue> { new(today, 720m) };

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.TodayTotalDisplay.Should().Be("12 min");
    }

    [Fact]
    public async Task A_converted_duration_total_keeps_the_plain_number_display()
    {
        var (sut, completions, metrics, refData, _, node) = NewSut();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var minutes = refData.Units.Single(u => u.Code == "minutes");
        var metric = new MetricDefinition
        { Id = Guid.NewGuid(), HabitNodeId = node.Id, SortOrder = 0, Type = MetricType.Seconds, UnitOfMeasureId = minutes.Id, Name = "Tempo" };
        metrics.Store[metric.Id] = metric;
        completions.DailySumByKey[(node.Id, metric.Id)] = new List<DailyValue> { new(today, 90m) };

        await sut.LoadAsync(node, DayBoundary.Utc);

        // 1.5 minutes: the unit label carries the meaning, so no h:mm override.
        sut.TodayTotalDisplay.Should().Be(1.5m.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture));
        sut.UnitCode.Should().Be("minutes");
    }

    [Fact]
    public async Task Bare_counter_without_metrics_falls_back_to_the_day_magnitude()
    {
        var (sut, completions, _, _, _, node) = NewSut();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        completions.MagnitudeByHabit[node.Id] = new List<DailyMagnitude> { new(today, 3m) };

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.TodayTotal.Should().Be(3m); // 3 taps
    }

    [Fact]
    public async Task No_completions_today_reads_zero_total()
    {
        var (sut, _, _, _, _, node) = NewSut();

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.TodayTotal.Should().Be(0m);
        sut.HasGoal.Should().BeFalse();
    }

    [Fact]
    public async Task GoalFraction_comes_from_an_active_rolling_goal()
    {
        var (sut, completions, _, _, goals, node) = NewSut();
        var goal = new Goal
        {
            Id = Guid.NewGuid(), HabitNodeId = node.Id, IsClosed = false,
            TargetValue = 10m, PeriodType = GoalPeriodType.Rolling, RollingDays = 30,
            ElementId = null, Name = "G",
        };
        goals.Store[goal.Id] = goal;
        // 4 completions inside the 30-day window → count-based goal → 4/10.
        for (var i = 0; i < 4; i++)
        {
            var when = Now.AddDays(-i);
            var id = Guid.NewGuid();
            completions.Store[id] = new Completion
            { Id = id, HabitNodeId = node.Id, CompletedAt = when.UtcDateTime, CompletedAtMs = when.ToUnixTimeMilliseconds() };
        }

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.HasGoal.Should().BeTrue();
        sut.GoalFraction.Should().BeApproximately(0.4, 0.001);
    }

    [Fact]
    public async Task Record_raises_an_open_record_module_action()
    {
        var (sut, _, _, _, _, node) = NewSut();
        await sut.LoadAsync(node, DayBoundary.Utc);
        TodayContentAction? raised = null;
        sut.ActionRequested += (_, a) => raised = a;

        sut.RecordCommand.Execute(null);

        raised.Should().Be(TodayContentAction.OpenRecordModule);
    }

    [Fact]
    public async Task Free_habit_hides_existing_goal()
    {
        var completions = new FakeCompletionService();
        var metrics = new FakeMetricDefinitionService();
        var refData = new FakeReferenceData();
        var goals = new FakeGoalService();
        var configs = new FakeHabitConfigService();
        var node = new HabitNode
        {
            Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "c",
            CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        configs.Store[node.Id] = new HabitConfig { HabitNodeId = node.Id, ScheduleType = ScheduleType.Free };
        goals.Store[Guid.NewGuid()] = new Goal
        {
            Id = Guid.NewGuid(), HabitNodeId = node.Id, TargetValue = 10m, PeriodType = GoalPeriodType.Open, Name = "G",
        };
        var sut = new CounterTodayContent(completions, metrics, refData, goals, new FakeClock(Now), configs);

        await sut.LoadAsync(node, DayBoundary.Utc);

        sut.HasGoal.Should().BeFalse();
        sut.GoalFraction.Should().Be(0d);
    }
}
