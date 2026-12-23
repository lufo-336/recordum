using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen.QuickAdd;

public class AbstinenceQuickAddViewModelTests
{
    private static readonly DateTimeOffset Epoch =
        new(2026, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private static (AbstinenceQuickAddViewModel vm, FakeAbstinenceService abstinence, FakeClock clock) Create()
    {
        var clock = new FakeClock(Epoch);
        var abstinence = new FakeAbstinenceService();
        var completions = new FakeCompletionService();
        var vm = new AbstinenceQuickAddViewModel(completions, abstinence, clock, null)
        {
            Node = new HabitNode { Id = Guid.NewGuid(), HabitType = HabitType.Resistance }
        };
        return (vm, abstinence, clock);
    }

    /// <summary>Load on a NotStarted habit → Status NotStarted, CanStart true, CanLapse false.</summary>
    [Fact]
    public async Task NotStarted_enables_start_only()
    {
        var (vm, _, _) = Create();
        // FakeAbstinenceService returns NotStarted by default when no state is seeded.

        await vm.LoadAsync(DayBoundary.Utc);

        vm.Status.Should().Be(AbstinenceStatus.NotStarted);
        vm.CanStart.Should().BeTrue();
        vm.CanLapse.Should().BeFalse();
    }

    /// <summary>After StartCommand → Status Abstaining, ElapsedDisplay non-empty, Changed raised.</summary>
    [Fact]
    public async Task Start_transitions_to_abstaining_and_raises_changed()
    {
        var (vm, abstinence, clock) = Create();
        await vm.LoadAsync(DayBoundary.Utc); // NotStarted

        // Pre-seed the state the fake service will return after Start.
        abstinence.States[vm.Node!.Id] = new AbstinenceState(
            AbstinenceStatus.Abstaining,
            clock.UtcNow.ToUnixTimeMilliseconds(),
            null);

        bool changedFired = false;
        vm.Changed += (_, _) => changedFired = true;

        await vm.StartCommand.ExecuteAsync(null);

        vm.Status.Should().Be(AbstinenceStatus.Abstaining);
        vm.ElapsedDisplay.Should().NotBeNullOrEmpty();
        changedFired.Should().BeTrue();
    }

    /// <summary>While Abstaining, LapseCommand → Status Relapsed, Changed raised.</summary>
    [Fact]
    public async Task Lapse_while_abstaining_transitions_to_relapsed_and_raises_changed()
    {
        var (vm, abstinence, clock) = Create();
        var id = vm.Node!.Id;

        // Load into Abstaining state.
        abstinence.States[id] = new AbstinenceState(
            AbstinenceStatus.Abstaining,
            clock.UtcNow.ToUnixTimeMilliseconds(),
            null);
        await vm.LoadAsync(DayBoundary.Utc);
        vm.Status.Should().Be(AbstinenceStatus.Abstaining);

        // Pre-seed the state the fake service will return after Lapse.
        abstinence.States[id] = new AbstinenceState(
            AbstinenceStatus.Relapsed,
            null,
            clock.UtcNow.ToUnixTimeMilliseconds());

        bool changedFired = false;
        vm.Changed += (_, _) => changedFired = true;

        await vm.LapseCommand.ExecuteAsync(null);

        vm.Status.Should().Be(AbstinenceStatus.Relapsed);
        changedFired.Should().BeTrue();
    }

    /// <summary>DSK-121: «Inizio» accettava «per un altro giorno» e partiva comunque da adesso.</summary>
    [Fact]
    public async Task Start_uses_the_chosen_completion_day()
    {
        var (vm, abstinence, _) = Create();
        await vm.LoadAsync(DayBoundary.Utc);
        vm.CompletionDate = new DateTime(2026, 5, 12);

        await vm.StartCommand.ExecuteAsync(null);

        abstinence.StartDays.Should().Equal(new DateOnly(2026, 5, 12));
        vm.Status.Should().Be(AbstinenceStatus.Abstaining);
    }

    [Fact]
    public async Task Starting_before_the_last_relapse_says_why_and_changes_nothing()
    {
        var (vm, abstinence, _) = Create();
        await vm.LoadAsync(DayBoundary.Utc);
        abstinence.StartFailure = day => new Recordum.Core.Errors.AbstinenceStartBeforeLastEndException(vm.Node!.Id, day);
        var changed = false;
        vm.Changed += (_, _) => changed = true;
        vm.CompletionDate = new DateTime(2026, 5, 12);

        await vm.StartCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(Recordum.Presentation.Resources.Strings.Abstinence_Error_BeforeLastEnd);
        (vm.Status, changed).Should().Be((AbstinenceStatus.NotStarted, false));

        abstinence.StartFailure = null;
        await vm.StartCommand.ExecuteAsync(null);
        vm.ErrorMessage.Should().BeNull("un inizio riuscito cancella l'avviso di prima");
    }

    /// <summary>«Quel giorno il periodo di prima non era ancora finito» restava sotto «Inizio» anche tornati a oggi.</summary>
    [Fact]
    public async Task What_was_wrong_with_a_day_is_not_said_of_the_next()
    {
        var (vm, abstinence, _) = Create();
        await vm.LoadAsync(DayBoundary.Utc);
        abstinence.StartFailure = day => new Recordum.Core.Errors.AbstinenceStartBeforeLastEndException(vm.Node!.Id, day);
        vm.CompletionDate = new DateTime(2026, 5, 12);
        await vm.StartCommand.ExecuteAsync(null);
        vm.CompletionDate = new DateTime(2026, 5, 12);
        vm.ErrorMessage.Should().NotBeNull("il giorno è ancora quello");

        vm.CompletionDate = new DateTime(2026, 5, 13);

        vm.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task Lapse_uses_the_chosen_completion_day()
    {
        var (vm, abstinence, clock) = Create();
        var id = vm.Node!.Id;
        abstinence.States[id] = new AbstinenceState(AbstinenceStatus.Abstaining, clock.UtcNow.ToUnixTimeMilliseconds(), null);
        await vm.LoadAsync(DayBoundary.Utc);
        vm.CompletionDate = new DateTime(2026, 5, 30);

        await vm.LapseCommand.ExecuteAsync(null);

        abstinence.LapseDays.Should().Equal(new DateOnly(2026, 5, 30));
    }

    [Fact]
    public async Task Lapse_before_start_shows_the_error_and_does_not_reload()
    {
        var (vm, _, _) = Create();
        var throwing = new ThrowingAbstinence();
        var sut = new AbstinenceQuickAddViewModel(new FakeCompletionService(), throwing, new FakeClock(Epoch), null)
        {
            Node = vm.Node,
        };
        bool changedFired = false;
        sut.Changed += (_, _) => changedFired = true;

        await sut.LapseCommand.ExecuteAsync(null);

        sut.ErrorMessage.Should().Be(Recordum.Presentation.Resources.Strings.Abstinence_Error_BeforeStart);
        changedFired.Should().BeFalse();
    }

    private static async Task<AbstinenceQuickAddViewModel> AbstainingAsync()
    {
        var (vm, abstinence, clock) = Create();
        abstinence.States[vm.Node!.Id] = new AbstinenceState(AbstinenceStatus.Abstaining, clock.UtcNow.ToUnixTimeMilliseconds(), null);
        await vm.LoadAsync(DayBoundary.Utc);
        return vm;
    }

    [Fact]
    public async Task RequestLapsePrompt_raises_the_event()
    {
        var vm = await AbstainingAsync();
        var raised = 0;
        vm.LapsePromptRequested += (_, _) => raised++;

        vm.RequestLapsePrompt();

        raised.Should().Be(1);
    }

    /// <summary>La domanda parte prima che la vista esista (schermata appena aperta dalla Home): resta ad aspettarla, e
    /// si consuma una volta sola.</summary>
    [Fact]
    public async Task Lapse_prompt_waits_for_a_view_that_is_not_there_yet()
    {
        var vm = await AbstainingAsync();
        vm.TakeLapsePrompt().Should().BeFalse("nessuno l'ha chiesta");

        vm.RequestLapsePrompt();

        vm.TakeLapsePrompt().Should().BeTrue();
        vm.TakeLapsePrompt().Should().BeFalse();
    }

    [Fact]
    public async Task RequestLapsePrompt_without_an_open_period_does_nothing()
    {
        var (vm, _, _) = Create();
        await vm.LoadAsync(DayBoundary.Utc);   // NotStarted: non c'è niente da chiudere
        var raised = 0;
        vm.LapsePromptRequested += (_, _) => raised++;

        vm.RequestLapsePrompt();

        raised.Should().Be(0);
        vm.TakeLapsePrompt().Should().BeFalse();
    }

    // ---- ricaduta a un istante, con nota (foglio del telefono, onda 5 Task 4) ----

    private static async Task<(AbstinenceQuickAddViewModel vm, FakeAbstinenceService abstinence, FakeNoteService notes, FakeClock clock)>
        AbstainingSinceAsync(TimeSpan before)
    {
        var clock = new FakeClock(Epoch);
        var abstinence = new FakeAbstinenceService();
        var notes = new FakeNoteService();
        var vm = new AbstinenceQuickAddViewModel(new FakeCompletionService(), abstinence, clock, null, notes)
        {
            Node = new HabitNode { Id = Guid.NewGuid(), HabitType = HabitType.Resistance },
        };
        abstinence.Periods[vm.Node.Id] = [new AbstinencePeriod
        {
            Id = Guid.NewGuid(), HabitNodeId = vm.Node.Id, StartedAtMs = (Epoch - before).ToUnixTimeMilliseconds(),
        }];
        abstinence.States[vm.Node.Id] = new AbstinenceState(
            AbstinenceStatus.Abstaining, (Epoch - before).ToUnixTimeMilliseconds(), null);
        await vm.LoadAsync(DayBoundary.Utc);
        return (vm, abstinence, notes, clock);
    }

    [Fact]
    public async Task StartedAt_is_the_start_of_the_open_period()
    {
        var (vm, _, _, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));

        vm.StartedAt.Should().Be(Epoch - TimeSpan.FromDays(3));
    }

    [Fact]
    public async Task LapseAt_closes_the_period_at_that_instant_and_raises_changed()
    {
        var (vm, abstinence, notes, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));
        var changed = 0;
        vm.Changed += (_, _) => changed++;
        var at = Epoch - TimeSpan.FromHours(5);

        var ok = await vm.LapseAtAsync(at, note: null);

        ok.Should().BeTrue();
        abstinence.LapseInstants.Should().Equal(at);
        vm.Status.Should().Be(AbstinenceStatus.Relapsed);
        changed.Should().Be(1);
        notes.Store.Should().BeEmpty();
    }

    [Fact]
    public async Task LapseAt_with_a_note_saves_a_quick_note_on_the_day_of_the_relapse()
    {
        var (vm, _, notes, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));
        var at = new DateTimeOffset(2026, 5, 30, 21, 15, 0, TimeSpan.Zero);

        await vm.LapseAtAsync(at, "  dopo cena  ");

        var note = notes.Store.Values.Should().ContainSingle().Subject;
        note.Category.Should().Be(NoteCategory.Veloce);
        note.HabitNodeId.Should().Be(vm.Node!.Id);
        note.BodyMd.Should().Be("dopo cena");
        note.TargetDate.Should().Be(new DateOnly(2026, 5, 30));
        note.CompletionId.Should().BeNull();
    }

    [Fact]
    public async Task LapseAt_with_a_blank_note_saves_no_note()
    {
        var (vm, _, notes, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));

        await vm.LapseAtAsync(Epoch, "   ");

        notes.Store.Should().BeEmpty();
    }

    [Fact]
    public async Task LapseAt_in_the_future_is_refused_with_a_message()
    {
        var (vm, abstinence, notes, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));

        var ok = await vm.LapseAtAsync(Epoch.AddMinutes(1), "x");

        ok.Should().BeFalse();
        vm.ErrorMessage.Should().Be(Recordum.Presentation.Resources.Strings.Abstinence_Error_Future);
        abstinence.LapseInstants.Should().BeEmpty();
        notes.Store.Should().BeEmpty();
        vm.Status.Should().Be(AbstinenceStatus.Abstaining);
    }

    [Fact]
    public async Task LapseAt_not_after_the_start_is_refused_with_a_message()
    {
        var (vm, abstinence, _, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));

        var ok = await vm.LapseAtAsync(Epoch - TimeSpan.FromDays(3), null);

        ok.Should().BeFalse();
        vm.ErrorMessage.Should().Be(Recordum.Presentation.Resources.Strings.Abstinence_Error_BeforeStartTime);
        abstinence.LapseInstants.Should().BeEmpty();
    }

    [Fact]
    public async Task LapseAt_now_is_accepted_and_clears_a_previous_error()
    {
        var (vm, abstinence, _, _) = await AbstainingSinceAsync(TimeSpan.FromDays(3));
        await vm.LapseAtAsync(Epoch.AddHours(1), null);

        var ok = await vm.LapseAtAsync(Epoch, null);

        ok.Should().BeTrue();
        vm.ErrorMessage.Should().BeNull();
        abstinence.LapseInstants.Should().Equal(Epoch);
    }

    [Fact]
    public async Task LapseAt_without_an_open_period_does_nothing()
    {
        var (vm, abstinence, _) = Create();
        await vm.LoadAsync(DayBoundary.Utc);

        var ok = await vm.LapseAtAsync(Epoch, null);

        ok.Should().BeFalse();
        abstinence.LapseInstants.Should().BeEmpty();
    }

    [Fact]
    public void LocalInstant_reads_day_and_time_on_the_device_clock()
    {
        var rome = TimeZoneInfo.CreateCustomTimeZone("T+2", TimeSpan.FromHours(2), "T+2", "T+2");
        var vm = new AbstinenceQuickAddViewModel(new FakeCompletionService(), new FakeAbstinenceService(),
            new FakeClock(Epoch, rome), null);

        var at = vm.LocalInstant(new DateOnly(2026, 5, 30), new TimeOnly(21, 15));

        at.UtcDateTime.Should().Be(new DateTime(2026, 5, 30, 19, 15, 0, DateTimeKind.Utc));
        vm.LocalNow.Hour.Should().Be(12);
    }

    [Fact]
    public void LocalInstant_moves_a_time_skipped_by_the_spring_change_forward_by_the_gap()
    {
        // Come Roma: +1, dall'ultima domenica di marzo alle 2:00 si passa a +2 (le 2:30 non esistono).
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2000, 1, 1), new DateTime(2099, 12, 31), TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday));
        var rome = TimeZoneInfo.CreateCustomTimeZone("T-Rome", TimeSpan.FromHours(1), "T-Rome", "T-Rome", "T-Rome-S", [rule]);
        var vm = new AbstinenceQuickAddViewModel(new FakeCompletionService(), new FakeAbstinenceService(),
            new FakeClock(new DateTimeOffset(2026, 4, 1, 10, 0, 0, TimeSpan.Zero), rome), null);

        var skipped = vm.LocalInstant(new DateOnly(2026, 3, 29), new TimeOnly(2, 30));
        var summer = vm.LocalInstant(new DateOnly(2026, 3, 29), new TimeOnly(12, 0));
        var winter = vm.LocalInstant(new DateOnly(2026, 3, 28), new TimeOnly(12, 0));

        skipped.UtcDateTime.Should().Be(new DateTime(2026, 3, 29, 1, 30, 0, DateTimeKind.Utc), "le 2:30 saltate diventano le 3:30");
        summer.UtcDateTime.Should().Be(new DateTime(2026, 3, 29, 10, 0, 0, DateTimeKind.Utc));
        winter.UtcDateTime.Should().Be(new DateTime(2026, 3, 28, 11, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task FreeForDisplay_names_the_time_since_the_start()
    {
        var (ui, culture) = (System.Globalization.CultureInfo.CurrentUICulture, System.Globalization.CultureInfo.CurrentCulture);
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture =
            new System.Globalization.CultureInfo("en-US");
        try
        {
            var (vm, _, _, _) = await AbstainingSinceAsync(TimeSpan.FromDays(23) + TimeSpan.FromHours(4));

            vm.FreeForDisplay.Should().Be("free for 23d 4h");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = ui;
            System.Globalization.CultureInfo.CurrentCulture = culture;
        }
    }

    private sealed class ThrowingAbstinence : IAbstinenceService
    {
        public Task<AbstinenceState> GetStateAsync(Guid habitNodeId, CancellationToken ct = default)
            => Task.FromResult(new AbstinenceState(AbstinenceStatus.Abstaining, 0, null));
        public Task<Guid?> StartAsync(Guid habitNodeId, DateOnly? day = null, CancellationToken ct = default) => Task.FromResult<Guid?>(null);
        public Task LapseAtAsync(Guid habitNodeId, DateTimeOffset at, CancellationToken ct = default) => Task.CompletedTask;
        public Task LapseAsync(Guid habitNodeId, DateOnly? day = null, CancellationToken ct = default)
            => throw new Recordum.Core.Errors.AbstinenceLapseBeforeStartException(habitNodeId, day ?? default);
        public Task<IReadOnlyList<AbstinencePeriod>> ListPeriodsAsync(
            Guid habitNodeId, DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<AbstinencePeriod>>([]);
        public Task DeletePeriodAsync(Guid periodId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
