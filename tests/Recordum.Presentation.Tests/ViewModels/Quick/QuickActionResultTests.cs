using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Home;
using Recordum.Presentation.ViewModels.Quick;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Quick;

/// <summary>Onda 5, Task 1: l'esito ricco delle azioni rapide (token per "Annulla", dati del toast) e ▶/■ della
/// sessione dalla Home, acceso solo dove la testa lo chiede (risposta 7 dell'autore: solo sul telefono).</summary>
public class QuickActionResultTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 5, 21);

    private sealed record Rig(
        CounterQuickActionHandler Sut, FakeCompletionService Completions, FakeActiveTimerService Timers,
        FakeMetricDefinitionService Metrics, FakeHabitConfigService Configs, Guid HabitId);

    private static Rig Counter(QuickActionOptions? options, TimerMode? timerMode = null, bool withMetric = false)
    {
        var clock = new FakeClock(Now);
        var completions = new FakeCompletionService();
        var timers = new FakeActiveTimerService(clock);
        var metrics = new FakeMetricDefinitionService();
        var configs = new FakeHabitConfigService();
        var habitId = Guid.NewGuid();
        if (timerMode is { } mode)
            configs.Store[habitId] = new HabitConfig { HabitNodeId = habitId, HasIntegratedTimer = true, TimerMode = mode };
        if (withMetric)
        {
            var m = new MetricDefinition { Id = Guid.NewGuid(), HabitNodeId = habitId, Name = "reps", Type = MetricType.Integer, SortOrder = 0 };
            metrics.Store[m.Id] = m;
        }
        var sut = options is null
            ? new CounterQuickActionHandler(completions, metrics, clock, new FakeResetTimeResolver(), configs, timers)
            : new CounterQuickActionHandler(completions, metrics, clock, new FakeResetTimeResolver(), configs, timers, options);
        return new Rig(sut, completions, timers, metrics, configs, habitId);
    }

    [Fact]
    public async Task A_bare_tap_returns_the_completion_to_undo_and_the_count_of_today()
    {
        var rig = Counter(options: null);
        await rig.Sut.ExecuteAsync(rig.HabitId, null);

        var result = await rig.Sut.ExecuteAsync(rig.HabitId, null);

        result.Handled.Should().BeTrue();
        result.Kind.Should().Be(QuickActionOutcomeKind.CounterIncremented);
        result.Undo.Should().BeOfType<CompletionUndoToken>()
            .Which.CompletionId.Should().Be(rig.Completions.LastRecord!.Id);
        result.TodayCount.Should().Be(2);
    }

    // Il "parametro muto" (CLAUDE.md §7): la stessa sessione col default e con l'interruttore acceso risponde diverso.
    [Fact]
    public async Task With_the_default_options_a_session_still_counts_one_as_on_the_computer_today()
    {
        var rig = Counter(options: null, timerMode: TimerMode.Session);

        var result = await rig.Sut.ExecuteAsync(rig.HabitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.CounterIncremented);
        rig.Timers.StartCalls.Should().BeEmpty();
        rig.Completions.LastRecord.Should().NotBeNull();
    }

    [Theory]
    [InlineData(TimerMode.Session)]
    [InlineData(TimerMode.Stopwatch)]
    [InlineData(TimerMode.Countdown)]
    public async Task With_the_switch_on_a_tap_starts_the_timer_of_any_session(TimerMode mode)
    {
        var rig = Counter(new QuickActionOptions(SessionTimerFromHome: true), mode);

        var result = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.SessionStarted);
        result.Undo.Should().BeNull("▶ non registra niente: non c'è niente da annullare");
        rig.Timers.StartCalls.Should().ContainSingle().Which.Should().Be((rig.HabitId, mode));
        rig.Completions.LastRecord.Should().BeNull();
    }

    [Fact]
    public async Task Today_passed_explicitly_also_starts_the_timer()
    {
        var rig = Counter(new QuickActionOptions(true), TimerMode.Session);

        var result = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, Today);

        result.Kind.Should().Be(QuickActionOutcomeKind.SessionStarted);
    }

    [Fact]
    public async Task A_running_session_stops_and_returns_the_session_and_the_timer_to_undo()
    {
        var rig = Counter(new QuickActionOptions(true), TimerMode.Session);
        await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);
        rig.Timers.StopWithSnapshotFactory = id => new TimerStopResult(
            new Completion { Id = Guid.NewGuid(), HabitNodeId = id },
            new ActiveTimerSnapshot(id, TimerMode.Session, 1_000, 0, null, 0),
            760);

        var result = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.SessionStopped);
        result.DurationSeconds.Should().Be(760);
        var token = result.Undo.Should().BeOfType<CompletionUndoToken>().Subject;
        token.StoppedTimer.Should().NotBeNull();
        token.StoppedTimer!.StartedAtMs.Should().Be(1_000);
        rig.Timers.Active.Should().BeEmpty();
    }

    [Fact]
    public async Task On_another_day_a_session_opens_the_sheet_and_leaves_the_timer_of_today_running()
    {
        var rig = Counter(new QuickActionOptions(true), TimerMode.Session);
        await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);

        var result = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, Today.AddDays(-1));

        result.Kind.Should().Be(QuickActionOutcomeKind.OpenSheetOrScreen);
        result.Handled.Should().BeFalse();
        rig.Timers.Active.Should().ContainSingle("il timer di oggi non si ferma da ieri");
    }

    [Fact]
    public async Task A_counter_with_series_and_a_timer_opens_the_sheet()
    {
        var rig = Counter(new QuickActionOptions(true), TimerMode.Session, withMetric: true);

        var result = await rig.Sut.ExecuteAsync(rig.HabitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.OpenSheetOrScreen);
        rig.Timers.StartCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_check_returns_its_completion_to_undo()
    {
        var cs = new FakeCompletionService();
        var sut = new ActionQuickActionHandler(cs, new FakeClock(Now), new FakeResetTimeResolver(), new FakeConfirmationDialog());

        var result = await sut.ExecuteAsync(Guid.NewGuid(), null);

        result.Kind.Should().Be(QuickActionOutcomeKind.Checked);
        result.Undo.Should().BeOfType<CompletionUndoToken>().Which.CompletionId.Should().Be(cs.LastRecord!.Id);
    }

    [Fact]
    public async Task Starting_an_abstinence_returns_the_period_to_undo()
    {
        var abstinence = new FakeAbstinenceService();
        var sut = new AbstinenceQuickActionHandler(abstinence, new FakeClock(Now), new FakeResetTimeResolver());
        var habitId = Guid.NewGuid();

        var result = await sut.ExecuteAsync(habitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.AbstinenceStarted);
        result.Undo.Should().BeOfType<AbstinenceStartUndoToken>().Which.PeriodId.Should().NotBe(Guid.Empty);
    }

    // ---- TEL5-1 (piano 2026-12-11-sessioni-con-durata, Task 4): +1 e ▶/■ separati sul contatore a sessioni ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Plus_one_on_session_counter_records_without_duration_even_with_the_switch_on(bool withExtraField)
    {
        var rig = Counter(new QuickActionOptions(SessionTimerFromHome: true), TimerMode.Stopwatch, withMetric: withExtraField);

        var result = await rig.Sut.ExecuteAsync(rig.HabitId, null);

        result.Kind.Should().Be(QuickActionOutcomeKind.CounterIncremented, "il +1 è una sessione senza durata, non il cronometro");
        rig.Timers.StartCalls.Should().BeEmpty();
        rig.Completions.LastRecord.Should().NotBeNull();
        rig.Completions.LastRecord!.DurationSeconds.Should().BeNull();
        result.Undo.Should().BeOfType<CompletionUndoToken>();
    }

    [Fact]
    public async Task Session_toggle_starts_then_stops_and_records_the_duration()
    {
        var rig = Counter(new QuickActionOptions(SessionTimerFromHome: true), TimerMode.Stopwatch);

        var started = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);
        var stopped = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, null);

        started.Kind.Should().Be(QuickActionOutcomeKind.SessionStarted);
        stopped.Kind.Should().Be(QuickActionOutcomeKind.SessionStopped);
        rig.Timers.StartCalls.Should().ContainSingle().Which.Mode.Should().Be(TimerMode.Stopwatch);
        stopped.Undo.Should().BeOfType<CompletionUndoToken>();
    }

    [Fact]
    public async Task Session_toggle_on_another_day_does_not_touch_today_timer()
    {
        var rig = Counter(new QuickActionOptions(SessionTimerFromHome: true), TimerMode.Stopwatch);

        var result = await rig.Sut.ToggleSessionTimerAsync(rig.HabitId, Today.AddDays(-1));

        result.Kind.Should().Be(QuickActionOutcomeKind.OpenSheetOrScreen);
        rig.Timers.StartCalls.Should().BeEmpty();
    }

    // Copre punto 8 della review: il toast del +1 su un giorno passato non dice "oggi" ma l'Annulla resta.
    [Fact]
    public async Task Retroactive_plus_one_keeps_undo_and_says_the_count_of_that_day()
    {
        var rig = Counter(new QuickActionOptions(SessionTimerFromHome: true), TimerMode.Stopwatch);
        var toast = new UndoToastViewModel(rig.Completions, new FakeAbstinenceService(), rig.Timers, new FakeClock(Now));

        var result = await rig.Sut.ExecuteAsync(rig.HabitId, Today.AddDays(-1));
        toast.Show("Lettura", result);

        result.Kind.Should().Be(QuickActionOutcomeKind.CounterIncremented);
        toast.IsVisible.Should().BeTrue();
        // TEL5-25 (b): non «oggi», ma il conteggio del giorno toccato.
        var day = Today.AddDays(-1);
        toast.Message.Should().Be(string.Format(System.Globalization.CultureInfo.CurrentCulture, Recordum.Presentation.Resources.Strings.Undo_CounterOnDay,
            "Lettura", result.TodayCount, day.ToString("d MMM", System.Globalization.CultureInfo.CurrentCulture)));
        result.TodayCount.Should().Be(1);
    }

    // Copre punto 9 della review: ToggleTimerAsync cattura TimerAlreadyActiveException e ActiveTimerNotFoundException risincronizzando lo stato.
    [Fact]
    public async Task ToggleSessionTimerAsync_catches_race_exceptions_and_resyncs()
    {
        var clock = new FakeClock(Now);
        var completions = new FakeCompletionService();
        var metrics = new FakeMetricDefinitionService();
        var configs = new FakeHabitConfigService();
        var habitId = Guid.NewGuid();
        configs.Store[habitId] = new HabitConfig { HabitNodeId = habitId, HasIntegratedTimer = true, TimerMode = TimerMode.Stopwatch };

        var racyStartTimers = new RacyActiveTimerService
        {
            FirstGetReturnsNull = true,
            ActiveTimer = new ActiveTimer { Id = Guid.NewGuid(), HabitNodeId = habitId, TimerMode = TimerMode.Stopwatch },
        };
        var sutStartRace = new CounterQuickActionHandler(completions, metrics, clock, new FakeResetTimeResolver(), configs, racyStartTimers);
        var startResult = await sutStartRace.ToggleSessionTimerAsync(habitId, null);
        startResult.Handled.Should().BeTrue();
        startResult.Undo.Should().BeNull();
        racyStartTimers.GetActiveCalls.Should().Be(2);

        var racyStopTimers = new RacyActiveTimerService
        {
            FirstGetReturnsActiveThenNull = true,
            ActiveTimer = new ActiveTimer { Id = Guid.NewGuid(), HabitNodeId = habitId, TimerMode = TimerMode.Stopwatch },
        };
        var sutStopRace = new CounterQuickActionHandler(completions, metrics, clock, new FakeResetTimeResolver(), configs, racyStopTimers);
        var stopResult = await sutStopRace.ToggleSessionTimerAsync(habitId, null);
        stopResult.Handled.Should().BeTrue();
        stopResult.Undo.Should().BeNull();
        racyStopTimers.GetActiveCalls.Should().Be(2);
    }

    private sealed class RacyActiveTimerService : IActiveTimerService
    {
        public bool FirstGetReturnsNull { get; set; }
        public bool FirstGetReturnsActiveThenNull { get; set; }
        public ActiveTimer? ActiveTimer { get; set; }
        public int GetActiveCalls { get; private set; }

        public ValueTask<ActiveTimer?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default)
        {
            GetActiveCalls++;
            if (FirstGetReturnsNull)
                return new(GetActiveCalls == 1 ? null : ActiveTimer);
            if (FirstGetReturnsActiveThenNull)
                return new(GetActiveCalls == 1 ? ActiveTimer : null);
            return new(ActiveTimer);
        }

        public ValueTask<ActiveTimer> StartAsync(Guid habitNodeId, TimerMode mode, CancellationToken ct = default) =>
            throw new TimerAlreadyActiveException(habitNodeId);

        public ValueTask<TimerStopResult> StopWithSnapshotAsync(Guid habitNodeId, CancellationToken ct = default) =>
            throw new ActiveTimerNotFoundException(habitNodeId);

        public ValueTask PauseAsync(Guid habitNodeId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask ResumeAsync(Guid habitNodeId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<Completion> StopAsync(Guid habitNodeId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<ActiveTimer> RestoreAsync(ActiveTimerSnapshot snapshot, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<int> StopWithoutRecordingAsync(Guid habitNodeId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask NextSegmentAsync(Guid habitNodeId, CancellationToken ct = default) => throw new NotSupportedException();
        public ValueTask<IReadOnlyList<ActiveTimer>> ListActiveAsync(CancellationToken ct = default) => throw new NotSupportedException();
    }
}
