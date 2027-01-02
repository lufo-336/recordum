using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Tests.Abstractions;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>Il giorno scelto per registrare (spec §6.1: "per un altro giorno", o un clic sulla mappa). Orologio al
/// 28/10/2026 alle 10:00, reset alle 05:00.</summary>
public class SelectedDayTests
{
    private static readonly DayBoundary Boundary = new(TimeZoneInfo.Utc, new TimeOnly(5, 0));
    private static readonly DateOnly Today = new(2026, 10, 28);
    private static readonly DateOnly Yesterday = new(2026, 10, 27);

    private static async Task<(HabitScreenRig Rig, Guid Id)> LoadAsync(HabitType type, DateTimeOffset? now = null)
    {
        var rig = HabitScreenViewModelFactory.CreateRig(now ?? new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero), Boundary);
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = type, Name = "h", CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        await rig.Vm.LoadAsync(id);
        return (rig, id);
    }

    private static Completion At(Guid habit, DateTimeOffset when) => new()
    {
        Id = Guid.NewGuid(), HabitNodeId = habit, CompletedAt = when.UtcDateTime, CompletedAtMs = when.ToUnixTimeMilliseconds(),
    };

    [Fact]
    public async Task A_new_subject_starts_on_today()
    {
        var (rig, _) = await LoadAsync(HabitType.Action);
        await rig.Vm.SelectDayAsync(Yesterday);

        var other = Guid.NewGuid();
        rig.Nodes.Store[other] = new HabitNode { Id = other, NodeType = NodeType.Habit, HabitType = HabitType.Action, Name = "o", CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        await rig.Vm.LoadAsync(other);

        rig.Vm.SelectedDay.Should().Be(Today);
        rig.Vm.IsSelectedDayToday.Should().BeTrue();
    }

    [Fact]
    public async Task Before_the_reset_the_selected_day_is_yesterday()
    {
        var (rig, _) = await LoadAsync(HabitType.Action, new DateTimeOffset(2026, 10, 28, 4, 30, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Yesterday);
        rig.Vm.IsSelectedDayToday.Should().BeTrue();
    }

    [Fact]
    public async Task Recording_follows_the_selected_day()
    {
        var (rig, _) = await LoadAsync(HabitType.Action);

        await rig.Vm.SelectDayAsync(Yesterday);
        rig.Vm.IsSelectedDayToday.Should().BeFalse();
        DateOnly.FromDateTime(rig.Vm.QuickAdd!.CompletionDate).Should().Be(Yesterday);

        await rig.Vm.QuickAdd.SaveAsync();

        rig.Completions.LastRecord!.IsRetroactive.Should().BeTrue();
        rig.Completions.LastRecord.CompletedAtMs.Should().Be(Boundary.NoonOf(Yesterday).ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Undo_touches_only_the_selected_day()
    {
        var (rig, id) = await LoadAsync(HabitType.Action);
        var y = At(id, new DateTimeOffset(2026, 10, 27, 20, 0, 0, TimeSpan.Zero));
        var t = At(id, new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
        rig.Completions.Store[y.Id] = y;
        rig.Completions.Store[t.Id] = t;

        await rig.Vm.SelectDayAsync(Yesterday);
        rig.Vm.CanUndoLast.Should().BeTrue();
        await rig.Vm.UndoLastCommand.ExecuteAsync(null);

        rig.Completions.Store.Keys.Should().BeEquivalentTo([t.Id]);
    }

    /// <summary>Salvate con un gesto, se ne vanno con un gesto; quello che c'era prima resta.</summary>
    [Fact]
    public async Task Undo_takes_away_all_the_sets_saved_together()
    {
        var rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 10, 28, 10, 0, 0, TimeSpan.Zero), Boundary);
        var (id, kg) = (Guid.NewGuid(), new MetricDefinition { Id = Guid.NewGuid(), Name = "Carico", Type = MetricType.Integer });
        kg.HabitNodeId = id;
        rig.Nodes.Store[id] = new HabitNode { Id = id, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "h", CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        rig.Metrics.Store[kg.Id] = kg;
        await rig.Configs.UpsertAsync(id, c => c.Repeatable = true);
        var before = At(id, new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
        rig.Completions.Store[before.Id] = before;
        await rig.Vm.LoadAsync(id);
        var panel = rig.Vm.QuickAdd.Should().BeOfType<CounterSeriesQuickAddViewModel>().Subject;
        panel.AddSeriesCommand.Execute(null);
        foreach (var (i, row) in panel.Series.Index()) row.Cells[0].IntegerValue = i + 1;

        await panel.SaveAsync();
        rig.Completions.Store.Should().HaveCount(3);
        await rig.Vm.UndoLastCommand.ExecuteAsync(null);

        rig.Completions.Store.Keys.Should().Equal(before.Id);
        await rig.Vm.UndoLastCommand.ExecuteAsync(null);
        rig.Completions.Store.Should().BeEmpty("poi si torna a toglierne una alla volta");
    }

    [Fact]
    public async Task Undo_belongs_to_the_habit_day_not_the_utc_day()
    {
        // Le 04:30 del 28 sono del 27 col reset alle 05:00: annullare il 28 non le tocca.
        var (rig, id) = await LoadAsync(HabitType.Action);
        var early = At(id, new DateTimeOffset(2026, 10, 28, 4, 30, 0, TimeSpan.Zero));
        rig.Completions.Store[early.Id] = early;

        await rig.Vm.SelectDayAsync(Today);

        rig.Vm.CanUndoLast.Should().BeFalse();
    }

    [Theory]
    [InlineData(HabitType.Resistance)]
    [InlineData(HabitType.Journal)]
    public async Task Undo_is_off_for_abstinence_and_journal(HabitType type)
    {
        var (rig, id) = await LoadAsync(type);
        var t = At(id, new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
        rig.Completions.Store[t.Id] = t;

        await rig.Vm.SelectDayAsync(Today);

        rig.Vm.CanUndoLast.Should().BeFalse();
    }

    [Fact]
    public async Task Back_to_today_returns_to_today()
    {
        var (rig, _) = await LoadAsync(HabitType.Action);
        await rig.Vm.SelectDayAsync(Yesterday);

        rig.Vm.BackToTodayCommand.Execute(null);
        await Task.Yield();

        rig.Vm.SelectedDay.Should().Be(Today);
        DateOnly.FromDateTime(rig.Vm.QuickAdd!.CompletionDate).Should().Be(Today);
    }

    [Fact]
    public async Task Case_is_resolved_on_load()
    {
        var (rig, _) = await LoadAsync(HabitType.Counter);
        rig.Vm.Case.Should().Be(HabitCase.CounterTap);
    }

    [Fact]
    public async Task Action_toggle_removes_the_day_completion()
    {
        var (rig, id) = await LoadAsync(HabitType.Action);
        var action = (ActionQuickAddViewModel)rig.Vm.QuickAdd!;

        await action.ToggleCommand.ExecuteAsync(null);
        action.IsDone.Should().BeTrue();
        rig.Completions.Store.Should().HaveCount(1);

        await action.ToggleCommand.ExecuteAsync(null);
        action.IsDone.Should().BeFalse();
        rig.Completions.Store.Should().BeEmpty();
    }

    [Fact]
    public async Task Action_is_done_reflects_the_selected_day()
    {
        var (rig, id) = await LoadAsync(HabitType.Action);
        var y = At(id, new DateTimeOffset(2026, 10, 27, 20, 0, 0, TimeSpan.Zero));
        rig.Completions.Store[y.Id] = y;
        var action = (ActionQuickAddViewModel)rig.Vm.QuickAdd!;

        await rig.Vm.SelectDayAsync(Yesterday);
        action.IsDone.Should().BeTrue();

        await rig.Vm.SelectDayAsync(Today);
        action.IsDone.Should().BeFalse();
    }

    // ---- Il computer resta acceso la notte: la schermata aperta passa al giorno nuovo da sola. ----

    private static readonly DateOnly Tomorrow = new(2026, 10, 29);

    private static async Task<(HabitScreenRig Rig, FakeTickSourceFactory Ticks)> OpenInTheEveningAsync(HabitType? type, DateTimeOffset? evening = null)
    {
        var ticks = new FakeTickSourceFactory();
        var rig = HabitScreenViewModelFactory.CreateRig(evening ?? new DateTimeOffset(2026, 10, 28, 23, 0, 0, TimeSpan.Zero), Boundary, ticks: ticks, webEditor: false);
        var id = Guid.NewGuid();
        rig.Nodes.Store[id] = new HabitNode
        {
            Id = id, NodeType = type is null ? NodeType.Group : NodeType.Habit, HabitType = type, Name = "h",
            CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        await rig.Vm.LoadAsync(id);
        return (rig, ticks);
    }

    private static async Task TickAtAsync(HabitScreenRig rig, FakeTickSourceFactory ticks, DateTimeOffset now)
    {
        rig.Clock.Set(now);
        ticks.TickAll();
        await Task.Delay(30);
    }

    [Fact]
    public async Task The_morning_after_the_button_records_for_the_new_day()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action);

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Tomorrow);
        rig.Vm.IsSelectedDayToday.Should().BeTrue();
        await rig.Vm.QuickAdd!.SaveAsync();
        rig.Completions.LastRecord!.IsRetroactive.Should().BeFalse("ieri non se lo aspetta nessuno: la schermata diceva «oggi»");
        rig.Completions.LastRecord.CompletedAtMs.Should().Be(rig.Clock.UtcNowMs);
    }

    [Fact]
    public async Task Midnight_is_not_a_new_day_for_a_habit_that_starts_at_five()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action);

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 4, 59, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Today);
        rig.Vm.IsSelectedDayToday.Should().BeTrue();
    }

    [Fact]
    public async Task A_day_chosen_by_hand_does_not_move()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action);
        await rig.Vm.SelectDayAsync(Yesterday);

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Yesterday);
    }

    [Fact]
    public async Task A_note_half_written_stays_on_its_day_and_the_screen_says_which()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action);
        rig.Vm.DayNote.Text = "a metà";
        var said = new List<string?>();
        rig.Vm.PropertyChanged += (_, e) => said.Add(e.PropertyName);

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Today);
        rig.Vm.DayNote.Text.Should().Be("a metà");
        rig.Vm.IsSelectedDayToday.Should().BeFalse();
        said.Should().Contain(nameof(HabitScreenViewModel.IsSelectedDayToday), "la riga «per mercoledì 28 ottobre» deve comparire");
    }

    [Fact]
    public async Task A_diary_half_written_stays_on_its_day_and_an_empty_one_moves()
    {
        var morning = new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero);
        var (writing, ticks) = await OpenInTheEveningAsync(HabitType.Journal);
        writing.Vm.JournalQuickEntry!.Draft = "Ieri sera";
        await TickAtAsync(writing, ticks, morning);
        writing.Vm.JournalQuickEntry.Day.Should().Be(Today);
        writing.Vm.SelectedDay.Should().Be(Today);

        var (empty, emptyTicks) = await OpenInTheEveningAsync(HabitType.Journal);
        await TickAtAsync(empty, emptyTicks, morning);
        empty.Vm.JournalQuickEntry!.Day.Should().Be(Tomorrow);
    }

    [Fact]
    public async Task Values_typed_in_the_evening_stay_on_that_day_until_they_are_recorded()
    {
        var ticks = new FakeTickSourceFactory();
        var rig = HabitScreenViewModelFactory.CreateRig(new DateTimeOffset(2026, 10, 28, 23, 0, 0, TimeSpan.Zero), Boundary, ticks: ticks, webEditor: false);
        var bench = new HabitNode { Id = Guid.NewGuid(), NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Panca", CreatedAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };
        rig.Nodes.Store[bench.Id] = bench;
        var reps = new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = bench.Id, Name = "Ripetizioni", Type = MetricType.Integer };
        rig.Metrics.Store[reps.Id] = reps;
        await rig.Vm.LoadAsync(bench.Id);
        var sets = (Recordum.Presentation.ViewModels.HabitScreen.QuickAdd.CounterSeriesQuickAddViewModel)rig.Vm.QuickAdd!;
        sets.Series[0].Cells[0].IntegerValue = 8;

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero));

        rig.Vm.SelectedDay.Should().Be(Today);
        rig.Vm.IsSelectedDayToday.Should().BeFalse("la riga «per mercoledì 28 ottobre» lo dice");
        ((Recordum.Presentation.ViewModels.HabitScreen.QuickAdd.CounterSeriesQuickAddViewModel)rig.Vm.QuickAdd!).Series[0].Cells[0].IntegerValue.Should().Be(8);
    }

    [Theory]
    [InlineData(0, 11)]   // guardava il mese di oggi: ora è novembre
    [InlineData(1, 9)]    // era andato a settembre: ci resta
    public async Task The_map_follows_only_if_it_showed_today(int stepsBack, int month)
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action, new DateTimeOffset(2026, 10, 31, 23, 0, 0, TimeSpan.Zero));
        for (var i = 0; i < stepsBack; i++) rig.Vm.Period.PreviousCommand.Execute(null);

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero));

        rig.Vm.Period.To.Month.Should().Be(month);
    }

    [Fact]
    public async Task An_open_group_counts_the_new_day()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(null);
        var before = rig.Tree.HomeCallCount;

        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 0, TimeSpan.Zero));
        rig.Tree.HomeCallCount.Should().BeGreaterThan(before, "«fatte oggi» è un altro oggi");

        var after = rig.Tree.HomeCallCount;
        await TickAtAsync(rig, ticks, new DateTimeOffset(2026, 10, 29, 8, 0, 1, TimeSpan.Zero));
        rig.Tree.HomeCallCount.Should().Be(after, "una volta sola, non a ogni battito");
    }

    [Fact]
    public async Task A_closed_screen_stops_counting_the_time()
    {
        var (rig, ticks) = await OpenInTheEveningAsync(HabitType.Action);
        ticks.RunningCount.Should().BeGreaterThan(0);
        rig.Vm.Dispose();
        ticks.RunningCount.Should().Be(0);
    }
}
