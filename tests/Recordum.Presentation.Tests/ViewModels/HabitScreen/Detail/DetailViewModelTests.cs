using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.Detail;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.Detail;

/// <summary>Il Dettaglio: quali pannelli ha un'abitudine, e quando legge. Oggi è martedì 22 dicembre 2026.</summary>
public sealed class DetailViewModelTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly FakeHabitSeriesQueryService _series = new();
    private readonly FakeHourlyDistributionQueryService _hourly = new();
    private readonly FakeHabitConfigService _configs = new();
    private readonly FakeGoalService _goals = new();
    private readonly FakeStreakAggregator _streaks = new();
    private readonly FakeEventBus _bus = new();
    private readonly FakeCompletionService _completions = new();
    private readonly DetailViewModel _vm;

    public DetailViewModelTests()
    {
        _goals.Records = _completions;
        _vm = new DetailViewModel(
            _goals, _streaks, _series, _hourly, _completions, new FakeMetricDefinitionService(), new FakeReferenceData(),
            _configs, new FakeAbstinenceService(), new FakeClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)), _bus,
            starts: new FakeHabitStartQueryService { Start = new DateOnly(2026, 1, 1) });
    }

    private static HabitNode Habit(HabitType type = HabitType.Action) => new()
    {
        Id = Guid.NewGuid(), Name = "h", NodeType = NodeType.Habit, HabitType = type, CreatedAt = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    private async Task<HabitNode> OpenAsync(HabitNode node)
    {
        _vm.IsOpen = true;
        await _vm.LoadAsync(node, DayBoundary.Utc);
        return node;
    }

    /// <summary>L'abitudine è di giugno, la sua storia di gennaio: l'obiettivo «da sempre» conta tutto, come il resto della colonna.</summary>
    [Fact]
    public async Task The_goal_since_always_starts_with_the_history()
    {
        var habit = Habit();
        _goals.Store[Guid.NewGuid()] = new Goal { Id = Guid.NewGuid(), HabitNodeId = habit.Id, Name = "G", TargetValue = 4, PeriodType = GoalPeriodType.Open };
        foreach (var at in new[] { new DateTimeOffset(2026, 1, 7, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 7, 7, 12, 0, 0, TimeSpan.Zero) })
        {
            var record = new Completion { Id = Guid.NewGuid(), HabitNodeId = habit.Id, CompletedAt = at.UtcDateTime, CompletedAtMs = at.ToUnixTimeMilliseconds() };
            _completions.Store[record.Id] = record;
        }

        await OpenAsync(habit);

        _vm.Goal.Actual.Should().Be(2);
    }

    // ---- quando legge ----

    [Fact]
    public async Task Nothing_is_read_until_someone_looks()
    {
        var habit = Habit();
        await _vm.LoadAsync(habit, DayBoundary.Utc);
        _bus.Publish(new CompletionRecordedPayload(Guid.NewGuid(), habit.Id, default));
        _series.Asked.Should().BeEmpty();
        _hourly.LastRange.Should().BeNull();
        _vm.ShowTrend.Should().BeFalse("niente pannelli vuoti in attesa");

        _vm.IsOpen = true;
        await _vm.RefreshAsync();
        _series.Asked.Should().ContainSingle();
        _vm.ShowTrend.Should().BeTrue();
    }

    [Fact]
    public async Task Closed_and_opened_again_it_reads_only_what_changed_meanwhile()
    {
        var habit = await OpenAsync(Habit());
        _vm.IsOpen = false;
        _vm.IsOpen = true;
        await _vm.RefreshAsync();
        _series.Asked.Should().ContainSingle("niente è cambiato");

        _vm.IsOpen = false;
        _bus.Publish(new CompletionRecordedPayload(Guid.NewGuid(), habit.Id, default));
        _vm.IsOpen = true;
        await _vm.RefreshAsync();
        _series.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_record_of_this_habit_is_read_at_once_and_one_of_another_is_not()
    {
        var habit = await OpenAsync(Habit());
        _bus.Publish(new CompletionRecordedPayload(Guid.NewGuid(), Guid.NewGuid(), default));
        _series.Asked.Should().ContainSingle();
        _bus.Publish(new CompletionDeletedPayload(Guid.NewGuid(), habit.Id, default));
        _series.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task Another_habit_does_not_open_on_the_panels_of_the_one_before()
    {
        await OpenAsync(Habit());
        _vm.IsOpen = false;
        await _vm.LoadAsync(Habit(HabitType.Resistance), DayBoundary.Utc);
        (_vm.ShowGoal || _vm.ShowTrend || _vm.ShowRuns || _vm.ShowHours).Should().BeFalse();
    }

    [Fact]
    public async Task The_answer_of_the_habit_before_arrives_late_and_is_dropped()
    {
        var gate = new TaskCompletionSource();
        _streaks.Runs.Add(new StreakRun(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 9), 9));
        _vm.IsOpen = true;
        _series.Gate = () => gate.Task;
        var first = _vm.LoadAsync(Habit(), DayBoundary.Utc);
        _series.Gate = null;
        var second = await OpenAsync(Habit(HabitType.Counter));
        _series.Add(second.Id, SeriesWhat.Times, Today, 1);
        gate.SetResult();
        await first;
        _vm.Node!.Id.Should().Be(second.Id);
        _vm.Trend.SelectedMeasure!.What.Should().Be(SeriesWhat.Times);
        _vm.Trend.Chart!.Series.Single().Label.Should().Be(_vm.Trend.SelectedMeasure!.Name);
    }

    [Fact]
    public async Task A_read_that_fails_is_tried_again()
    {
        _vm.IsOpen = true;
        _series.Gate = () => throw new InvalidOperationException("disco");
        await FluentActions.Awaiting(() => _vm.LoadAsync(Habit(), DayBoundary.Utc)).Should().ThrowAsync<InvalidOperationException>();
        _series.Gate = null;
        await _vm.RefreshAsync();
        _vm.Trend.Chart.Should().NotBeNull();
    }

    // ---- che cosa mostra ----

    [Theory]
    [InlineData(HabitType.Action, ScheduleType.Daily, true, true, true, true)]
    [InlineData(HabitType.Counter, ScheduleType.Daily, true, true, true, true)]
    [InlineData(HabitType.State, ScheduleType.Daily, true, true, true, true)]
    [InlineData(HabitType.Journal, ScheduleType.Daily, true, true, true, true)]
    [InlineData(HabitType.Counter, ScheduleType.Free, false, true, false, true)]      // quando capita: né obiettivo né giorni di fila
    [InlineData(HabitType.Resistance, ScheduleType.Daily, false, false, true, false)] // niente registrazioni: solo i suoi periodi
    [InlineData(HabitType.Resistance, ScheduleType.Free, false, false, true, false)]
    public async Task Every_kind_has_its_own_panels(HabitType type, ScheduleType schedule, bool goal, bool trend, bool runs, bool hours)
    {
        var habit = Habit(type);
        _configs.Store[habit.Id] = new HabitConfig { HabitNodeId = habit.Id, ScheduleType = schedule };
        await OpenAsync(habit);
        (_vm.ShowGoal, _vm.ShowTrend, _vm.ShowRuns, _vm.ShowHours).Should().Be((goal, trend, runs, hours));
    }

    [Fact]
    public async Task A_goal_left_on_a_free_habit_is_not_shown_and_draws_no_line()
    {
        var habit = Habit(HabitType.Counter);
        _configs.Store[habit.Id] = new HabitConfig { HabitNodeId = habit.Id, ScheduleType = ScheduleType.Free };
        _goals.Store[Guid.NewGuid()] = new Goal { HabitNodeId = habit.Id, Name = "g", TargetValue = 10m, PeriodType = GoalPeriodType.Rolling, RollingDays = 1 };
        await OpenAsync(habit);
        _vm.Goal.IsEmpty.Should().BeTrue();
        _vm.Trend.Chart!.References.Should().BeEmpty();
    }

    [Fact]
    public async Task A_group_has_no_detail()
    {
        await OpenAsync(new HabitNode { Id = Guid.NewGuid(), Name = "g", NodeType = NodeType.Group });
        _series.Asked.Should().BeEmpty();
        (_vm.ShowGoal || _vm.ShowTrend || _vm.ShowRuns || _vm.ShowHours).Should().BeFalse();
    }

    [Fact]
    public async Task The_period_chosen_for_the_trend_is_the_one_of_the_hours_too()
    {
        await OpenAsync(Habit());
        _hourly.LastRange.Should().Be((Today.AddDays(-29), Today));
        await _vm.Trend.SetRangeAsync(TrendRange.Year);
        _hourly.LastRange.Should().Be((Today.AddDays(-364), Today));
        await _vm.Trend.SetRangeAsync(TrendRange.All);
        _hourly.LastRange.Should().Be((new DateOnly(2026, 1, 1), Today));
    }

    [Fact]
    public async Task Setting_a_goal_asks_the_screen_to_open_configure()
    {
        await OpenAsync(Habit());
        var asked = 0;
        _vm.GoalRequested += (_, _) => asked++;
        _vm.SetGoalCommand.Execute(null);
        asked.Should().Be(1);
    }

    [Fact]
    public void Dispose_stops_listening()
    {
        _bus.HasSubscribers.Should().BeTrue();
        _vm.Dispose();
        _bus.HasSubscribers.Should().BeFalse();
    }
}
