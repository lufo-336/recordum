using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Quick;
using Recordum.Presentation.ViewModels.Timer;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Home;

/// <summary>Onda 5, Task 2: "Annulla" per 5 s dopo un tocco che registra (spec telefono §10.1, fogli.html schermo 1 e 4;
/// parole decise dall'autore il 2026-12-04).</summary>
public class UndoToastViewModelTests
{
    private static readonly DateTimeOffset T0 = new(2026, 5, 21, 10, 0, 0, TimeSpan.Zero);

    private sealed class Rig
    {
        public FakeClock Clock { get; } = new(T0);
        public FakeCompletionService Completions { get; } = new();
        public FakeAbstinenceService Abstinence { get; } = new();
        public FakeActiveTimerService Timers { get; } = new();
        public ManualTickSourceFactory Ticks { get; } = new();
        public UndoToastViewModel Sut { get; }

        public Rig() => Sut = new UndoToastViewModel(Completions, Abstinence, Timers, Clock, Ticks);

        public void Advance(TimeSpan d)
        {
            Clock.Advance(d);
            Ticks.FireAll();
        }
    }

    private static string F(string format, params object[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    private static QuickActionResult PlusOne(Guid habit, Guid completion, int count) =>
        new(QuickActionOutcomeKind.CounterIncremented, new CompletionUndoToken(habit, completion), TodayCount: count);

    [Fact]
    public void A_plus_one_on_a_past_day_says_the_count_of_that_day()
    {
        // TEL5-25 (b): il +1 retroattivo diceva «ProvaSessioni · fatto» invece del conteggio.
        var rig = new Rig();
        var day = new DateOnly(2026, 12, 13);

        rig.Sut.Show("ProvaSessioni", new QuickActionResult(QuickActionOutcomeKind.CounterIncremented,
            new CompletionUndoToken(Guid.NewGuid(), Guid.NewGuid()), TodayCount: 2, IsRetroactive: true, Day: day));

        rig.Sut.Message.Should().Be(F(Strings.Undo_CounterOnDay, "ProvaSessioni", 2, DayText.Short(day)));
    }

    [Fact]
    public void A_past_day_plus_one_without_its_day_stays_neutral()
    {
        var rig = new Rig();

        rig.Sut.Show("ProvaSessioni", new QuickActionResult(QuickActionOutcomeKind.CounterIncremented,
            new CompletionUndoToken(Guid.NewGuid(), Guid.NewGuid()), TodayCount: 2, IsRetroactive: true));

        rig.Sut.Message.Should().Be(F(Strings.Undo_Checked, "ProvaSessioni"));
    }

    [Fact]
    public void Show_makes_the_toast_visible_with_the_words_of_the_tap()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();

        rig.Sut.Show("Caffè", PlusOne(habit, Guid.NewGuid(), 3));
        rig.Sut.IsVisible.Should().BeTrue();
        rig.Sut.Message.Should().Be(F(Strings.Undo_Counter, "Caffè", 3));

        rig.Sut.Show("Stretching", new QuickActionResult(QuickActionOutcomeKind.Checked, new CompletionUndoToken(habit, Guid.NewGuid())));
        rig.Sut.Message.Should().Be(F(Strings.Undo_Checked, "Stretching"));

        rig.Sut.Show("Allenamento", new QuickActionResult(QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(habit, Guid.NewGuid(), new ActiveTimerSnapshot(habit, TimerMode.Session, 1, 0, null, 0)), DurationSeconds: 760));
        rig.Sut.Message.Should().Be(F(Strings.Undo_Session, "Allenamento", "12:40"));

        rig.Sut.Show("Senza fumo", new QuickActionResult(QuickActionOutcomeKind.AbstinenceStarted, new AbstinenceStartUndoToken(habit, Guid.NewGuid())));
        rig.Sut.Message.Should().Be(F(Strings.Undo_AbstinenceStarted, "Senza fumo"));
    }

    [Fact]
    public void A_session_of_an_hour_or_more_shows_the_hours()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();

        rig.Sut.Show("Studio", new QuickActionResult(QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(habit, Guid.NewGuid(), new ActiveTimerSnapshot(habit, TimerMode.Stopwatch, 1, null, null, 0)), DurationSeconds: 3725));

        rig.Sut.Message.Should().Be(F(Strings.Undo_Session, "Studio", "1:02:05"));
    }

    [Fact]
    public void Nothing_to_undo_shows_nothing()
    {
        var rig = new Rig();

        rig.Sut.Show("Meditazione", new QuickActionResult(QuickActionOutcomeKind.SessionStarted));

        rig.Sut.IsVisible.Should().BeFalse();
    }

    [Fact]
    public void The_toast_goes_away_by_itself_after_five_seconds()
    {
        var rig = new Rig();
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), Guid.NewGuid(), 1));

        rig.Advance(TimeSpan.FromMilliseconds(4_900));
        rig.Sut.IsVisible.Should().BeTrue();

        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Sut.IsVisible.Should().BeFalse();
        rig.Ticks.Sources.Should().OnlyContain(s => !s.IsRunning, "un toast nascosto non tiene battiti accesi");
    }

    [Fact]
    public void A_second_tap_replaces_the_toast_and_restarts_the_five_seconds()
    {
        var rig = new Rig();
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), Guid.NewGuid(), 1));
        rig.Advance(TimeSpan.FromSeconds(4));

        rig.Sut.Show("Acqua", PlusOne(Guid.NewGuid(), Guid.NewGuid(), 2));
        rig.Advance(TimeSpan.FromSeconds(4));

        rig.Sut.IsVisible.Should().BeTrue();
        rig.Sut.Message.Should().Be(F(Strings.Undo_Counter, "Acqua", 2));
        rig.Advance(TimeSpan.FromSeconds(1));
        rig.Sut.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Undo_removes_exactly_the_completion_the_tap_created()
    {
        var rig = new Rig();
        var completion = Guid.NewGuid();
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), completion, 3));

        await rig.Sut.UndoCommand.ExecuteAsync(null);

        rig.Completions.DeleteCalls.Should().Equal(completion);
        rig.Timers.RestoreCalls.Should().BeEmpty();
        rig.Sut.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Undo_after_stop_removes_the_session_and_puts_the_timer_back()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();
        var completion = Guid.NewGuid();
        var snapshot = new ActiveTimerSnapshot(habit, TimerMode.Session, 1_000, 2, null, 300_000);
        rig.Sut.Show("Allenamento", new QuickActionResult(QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(habit, completion, snapshot), DurationSeconds: 60));

        await rig.Sut.UndoCommand.ExecuteAsync(null);

        rig.Completions.DeleteCalls.Should().Equal(completion);
        rig.Timers.RestoreCalls.Should().Equal(snapshot);
    }

    // Review del Task 2 (MEDIA): fermata la sessione, l'utente la riavvia entro 5 s e poi tocca Annulla. Il timer di prima
    // non si può rimettere: la sessione registrata non va cancellata (prima si perdeva).
    [Fact]
    public async Task Undo_after_stop_keeps_the_session_when_a_timer_runs_again()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();
        var completion = Guid.NewGuid();
        rig.Sut.Show("Allenamento", new QuickActionResult(QuickActionOutcomeKind.SessionStopped,
            new CompletionUndoToken(habit, completion, new ActiveTimerSnapshot(habit, TimerMode.Session, 1_000, 0, null, 0)),
            DurationSeconds: 60));
        rig.Timers.Active.Add(new ActiveTimer { Id = Guid.NewGuid(), HabitNodeId = habit, StartedAtMs = 2_000, TimerMode = TimerMode.Session });

        await rig.Sut.UndoCommand.ExecuteAsync(null);

        rig.Completions.DeleteCalls.Should().BeEmpty();
        rig.Sut.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Undo_of_a_start_removes_the_period_it_opened()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();
        var period = await rig.Abstinence.StartAsync(habit);
        rig.Sut.Show("Senza fumo", new QuickActionResult(QuickActionOutcomeKind.AbstinenceStarted, new AbstinenceStartUndoToken(habit, period!.Value)));

        await rig.Sut.UndoCommand.ExecuteAsync(null);

        rig.Abstinence.Periods[habit].Should().BeEmpty();
        (await rig.Abstinence.GetStateAsync(habit)).Status.Should().Be(AbstinenceStatus.NotStarted);
    }

    [Fact]
    public async Task A_failing_undo_does_not_crash_and_closes_the_toast()
    {
        var rig = new Rig();
        rig.Completions.NextException = new InvalidOperationException("boom");
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), Guid.NewGuid(), 1));

        var undo = async () => await rig.Sut.UndoCommand.ExecuteAsync(null);

        await undo.Should().NotThrowAsync();
        rig.Sut.IsVisible.Should().BeFalse();
        rig.Sut.IsUndoing.Should().BeFalse();
    }

    [Fact]
    public async Task Undo_cannot_run_twice()
    {
        var rig = new Rig();
        var gate = new TaskCompletionSource();
        var completion = Guid.NewGuid();
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), completion, 1));
        rig.Completions.DeleteGate = gate.Task;

        var first = rig.Sut.UndoCommand.ExecuteAsync(null);
        rig.Sut.IsUndoing.Should().BeTrue();
        rig.Sut.UndoCommand.CanExecute(null).Should().BeFalse();
        await rig.Sut.UndoCommand.ExecuteAsync(null); // AsyncRelayCommand non consulta CanExecute: la guardia è dentro
        gate.SetResult();
        await first;

        rig.Completions.DeleteCalls.Should().Equal(completion);
    }

    [Fact]
    public void A_stop_from_the_timer_bar_shows_the_session_to_undo()
    {
        var rig = new Rig();
        var habit = Guid.NewGuid();
        var stop = new TimerStopResult(new Completion { Id = Guid.NewGuid(), HabitNodeId = habit },
            new ActiveTimerSnapshot(habit, TimerMode.Session, 1, 0, null, 0), 125);

        rig.Sut.ShowStopped(new SessionStoppedEventArgs(habit, "Meditazione", stop));

        rig.Sut.IsVisible.Should().BeTrue();
        rig.Sut.Message.Should().Be(F(Strings.Undo_Session, "Meditazione", "02:05"));
    }

    [Fact]
    public void Dispose_releases_the_tick_source()
    {
        var rig = new Rig();
        rig.Sut.Show("Caffè", PlusOne(Guid.NewGuid(), Guid.NewGuid(), 1));

        rig.Sut.Dispose();

        rig.Ticks.Sources.Should().OnlyContain(s => s.IsDisposed);
    }
}
