using System.Collections.Immutable;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.HomeRow;
using Recordum.Core.Models;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels;
using Recordum.Presentation.ViewModels.Quick;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels;

public class HomeRowViewModelTests
{
    private static HomeTreeRow Sample(Guid id, string name = "x", PinScope scope = PinScope.None, bool archived = false, HabitType? type = HabitType.Action) =>
        new(id, null, name, "#000000", type, null, 0, false, scope, 0, archived, ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty);

    // TEL5-1 Task 4: +1 e ▶/■ sono gesti separati su entrambe le teste. QuickLogGlyph resta Plus (il +1),
    // mentre ShowSessionToggle/SessionToggleGlyph espongono Play o Stop su oggi.
    [Theory]
    [InlineData(false, false, QuickLogGlyph.Play)]
    [InlineData(false, true, QuickLogGlyph.Stop)]
    [InlineData(true, false, QuickLogGlyph.Play)]
    [InlineData(true, true, QuickLogGlyph.Stop)]
    public void A_session_row_shows_play_or_stop_only_where_the_head_asks(bool fromHome, bool running, QuickLogGlyph expected)
    {
        var row = Sample(Guid.NewGuid(), type: HabitType.Counter) with { HasSessionTimer = true, IsSessionTimerRunning = running };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService()) { SessionToggleFromHome = fromHome };

        sut.QuickLogGlyph.Should().Be(QuickLogGlyph.Plus);
        sut.ShowSessionToggle.Should().BeTrue();
        sut.SessionToggleGlyph.Should().Be(expected);
    }

    // Review del Task 2 (BASSA): su un giorno passato non si tocca il timer di oggi: ▶/■ resta spento e resta il +.
    [Fact]
    public void On_a_past_day_a_session_row_shows_the_plus()
    {
        var row = Sample(Guid.NewGuid(), type: HabitType.Counter) with { HasSessionTimer = true, IsSessionTimerRunning = true };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService())
            { SessionToggleFromHome = true, RecordDay = new DateOnly(2026, 5, 20) };

        sut.QuickLogGlyph.Should().Be(QuickLogGlyph.Plus);
        sut.ShowSessionToggle.Should().BeFalse();
    }

    [Theory]
    [InlineData(HabitType.Action, QuickLogGlyph.Check)]
    [InlineData(HabitType.Counter, QuickLogGlyph.Plus)]
    [InlineData(HabitType.State, QuickLogGlyph.Sliders)]
    [InlineData(HabitType.Journal, QuickLogGlyph.Pen)]
    [InlineData(HabitType.Resistance, QuickLogGlyph.RotateCcw)]
    [InlineData(null, QuickLogGlyph.None)]
    public void The_glyph_follows_the_type_when_there_is_no_session(HabitType? type, QuickLogGlyph expected)
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: type), 0, new FakeHabitNodeService(), new FakePurgeService())
            { SessionToggleFromHome = true };

        sut.QuickLogGlyph.Should().Be(expected);
    }

    [Fact]
    public void IsGroup_true_when_HabitType_is_null()
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: null), 0, new FakeHabitNodeService(), new FakePurgeService());
        sut.IsGroup.Should().BeTrue();
    }

    [Fact]
    public async Task SetPinScopeCommand_calls_service()
    {
        var fakeService = new FakeHabitNodeService();
        var id = Guid.NewGuid();
        var sut = new HomeRowViewModel(Sample(id), 0, fakeService, new FakePurgeService());

        await sut.SetPinScopeCommand.ExecuteAsync(PinScope.Global);

        fakeService.PinScopeCalls.Should().ContainSingle().Which.Should().Be((id, PinScope.Global));
        sut.PinScope.Should().Be(PinScope.Global);
    }

    [Fact]
    public async Task SoftDeleteCommand_calls_service()
    {
        var fakeService = new FakeHabitNodeService();
        var id = Guid.NewGuid();
        var sut = new HomeRowViewModel(Sample(id), 0, fakeService, new FakePurgeService());

        await sut.SoftDeleteCommand.ExecuteAsync(null);

        fakeService.SoftDeleteCalls.Should().Contain(id);
    }

    [Fact]
    public async Task CommitRename_rolls_back_on_service_failure()
    {
        var fakeService = new FakeHabitNodeService();
        var id = Guid.NewGuid();
        fakeService.Store[id] = new HabitNode { Id = id, Name = "old" };
        var sut = new HomeRowViewModel(Sample(id, "old"), 0, fakeService, new FakePurgeService());

        sut.BeginRenameCommand.Execute(null);
        sut.PendingName = "new";
        fakeService.NextException = new InvalidOperationException("boom");

        await sut.CommitRenameCommand.ExecuteAsync(null);

        sut.Name.Should().Be("old");
        sut.IsRenaming.Should().BeFalse();
    }

    [Fact]
    public void ContextMenu_visibility_for_Active_habit()
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: HabitType.Action), 0, new FakeHabitNodeService(), new FakePurgeService());
        sut.CurrentTab = HomeTab.Active;

        sut.ShowRenameMenu.Should().BeTrue();
        sut.ShowPinMenu.Should().BeTrue();
        sut.ShowArchive.Should().BeTrue();
        sut.ShowUnarchive.Should().BeFalse();
        sut.ShowSoftDelete.Should().BeTrue();
        sut.ShowRestore.Should().BeFalse();
        sut.ShowPurge.Should().BeFalse();
    }

    [Fact]
    public void ContextMenu_visibility_for_Active_group_hides_Pin()
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: null), 0, new FakeHabitNodeService(), new FakePurgeService());
        sut.CurrentTab = HomeTab.Active;

        sut.ShowPinMenu.Should().BeFalse();
        sut.ShowArchive.Should().BeTrue();
        sut.ShowSoftDelete.Should().BeTrue();
    }

    [Fact]
    public void ContextMenu_visibility_for_Archived()
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), archived: true), 0, new FakeHabitNodeService(), new FakePurgeService());
        sut.CurrentTab = HomeTab.Archived;

        sut.ShowRenameMenu.Should().BeTrue();
        sut.ShowPinMenu.Should().BeFalse();
        sut.ShowArchive.Should().BeFalse();
        sut.ShowUnarchive.Should().BeTrue();
        sut.ShowSoftDelete.Should().BeTrue();
        sut.ShowRestore.Should().BeFalse();
        sut.ShowPurge.Should().BeFalse();
    }

    [Fact]
    public void ContextMenu_visibility_for_Trash()
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid()), 0, new FakeHabitNodeService(), new FakePurgeService());
        sut.CurrentTab = HomeTab.Trash;

        sut.ShowRenameMenu.Should().BeFalse();
        sut.ShowPinMenu.Should().BeFalse();
        sut.ShowArchive.Should().BeFalse();
        sut.ShowUnarchive.Should().BeFalse();
        sut.ShowSoftDelete.Should().BeFalse();
        sut.ShowRestore.Should().BeTrue();
        sut.ShowPurge.Should().BeTrue();
    }

    [Fact]
    public async Task CommitRename_persists_via_UpdateAsync_on_success()
    {
        var fakeService = new FakeHabitNodeService();
        var id = Guid.NewGuid();
        fakeService.Store[id] = new HabitNode { Id = id, Name = "old" };
        var sut = new HomeRowViewModel(Sample(id, "old"), 0, fakeService, new FakePurgeService());

        sut.BeginRenameCommand.Execute(null);
        sut.PendingName = "new";
        await sut.CommitRenameCommand.ExecuteAsync(null);

        sut.Name.Should().Be("new");
        fakeService.Store[id].Name.Should().Be("new");
        sut.IsRenaming.Should().BeFalse();
    }

    // ---- Onda 2.1: key figure + strip ----

    private static HomeTreeRow CounterRow(Guid id, decimal total, string? unit) =>
        new(id, null, "c", "#000000", HabitType.Counter, null, 0, false, PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty,
            CompletionsLast14Days: ImmutableArray.Create(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14),
            TodayCounterTotal: total, TodayCounterUnitCode: unit);

    private static HomeTreeRow StateRow(Guid id, decimal value, ScaleTemplate? scale = null) =>
        new(id, null, "s", "#000000", HabitType.State, null, 0, true, PinScope.None, 0, false,
            ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty,
            TodayStateValue: value, StateScale: scale);

    [Fact]
    public void Counter_key_figure_shows_total_with_unit()
    {
        var sut = new HomeRowViewModel(CounterRow(Guid.NewGuid(), 22m, "pg"), 0,
            new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureKind.Should().Be(KeyFigureKind.CounterTotal);
        sut.KeyFigureText.Should().Be("22 pg");
        sut.ShowKeyFigure.Should().BeTrue();
    }

    [Fact]
    public void Counter_key_figure_reads_a_unitless_duration_total_as_a_duration()
    {
        // A duration (Seconds) metric with no unit stores raw seconds and has nothing to convert into:
        // the row must read "12 min" like the records list, not the bare "720" (W23-VF2, TEL5-19).
        var row = CounterRow(Guid.NewGuid(), 720m, null) with { TodayCounterIsDuration = true };
        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureText.Should().Be("12 min");
    }

    [Fact]
    public void Counter_key_figure_keeps_the_converted_value_when_the_duration_has_a_time_unit()
    {
        // Already converted upstream (90s → 1.5 minutes): the unit label path must stay untouched.
        var row = CounterRow(Guid.NewGuid(), 1.5m, "minutes") with { TodayCounterIsDuration = true };
        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureText.Should().Be("1,5 minutes".Replace(',', System.Globalization.CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0]));
    }

    [Fact]
    public void State_key_figure_shows_scale_label()
    {
        var sut = new HomeRowViewModel(StateRow(Guid.NewGuid(), 3, new ScaleTemplate { MinValue = 1, MaxValue = 5, Anchors = TestScales.Anchors(1, "Male", "Così", "Bene") }), 0,
            new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureKind.Should().Be(KeyFigureKind.StateValue);
        sut.KeyFigureText.Should().Be("Bene");
    }

    [Fact]
    public void State_key_figure_on_a_past_cell_reads_that_days_value_not_todays()
    {
        var scale = new ScaleTemplate { MinValue = 1, MaxValue = 5, Anchors = TestScales.Anchors(1, "Male", "Così", "Bene") };
        var values = ImmutableArray.CreateRange(new decimal?[] { null, null, null, null, null, null, null, null, null, null, null, null, 1m, 3m });
        var row = StateRow(Guid.NewGuid(), 3m, scale) with
        {
            CompletionsLast14Days = ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1),
            ValuesLast14Days = values,
        };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService(), daysBack: 1);

        sut.KeyFigureText.Should().Be("Male");   // yesterday = 1, today = 3 ("Bene")
    }

    [Fact]
    public void State_key_figure_without_scale_is_the_bare_number()
    {
        var sut = new HomeRowViewModel(StateRow(Guid.NewGuid(), 3), 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureText.Should().Be("3");
    }

    [Fact]
    public void A_State_at_zero_today_is_a_recorded_cell_with_zero_intensity_and_the_zero_name()
    {
        // Review Focus 1: 0..10 scale (NRS-like). A recorded 0 is not an empty day, and the figure says the name of 0.
        var scale = new ScaleTemplate { MinValue = 0, MaxValue = 10, Anchors = TestScales.Anchors(0, "Niente dolore") };
        var values = ImmutableArray.CreateRange(new decimal?[] { null, null, null, null, null, null, null, null, null, null, null, null, 5m, 0m });
        var row = StateRow(Guid.NewGuid(), 0m, scale) with
        {
            CompletionsLast14Days = ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1),
            ValuesLast14Days = values,
        };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureText.Should().Be("Niente dolore");
        sut.StripCells[^1].On.Should().BeTrue("a recorded 0 is registered");
        sut.StripCells[^3].On.Should().BeFalse("no value is not registered");
        sut.StripFractions[^1].Should().Be(0d);
        sut.StripFractions[^2].Should().Be(0.5d);
    }

    [Fact]
    public async Task Action_streak_key_figure_fills_after_LoadKeyFigureAsync()
    {
        var id = Guid.NewGuid();
        var aggregator = new FakeStreakAggregator();
        aggregator.Runs.Add(new StreakRun(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 12), 12, IsCurrent: true));
        var sut = new HomeRowViewModel(Sample(id, type: HabitType.Action), 0,
            new FakeHabitNodeService(), new FakePurgeService(),
            uiPrefs: null, streaks: aggregator, clock: new FakeClock());

        sut.KeyFigureKind.Should().Be(KeyFigureKind.Streak);
        sut.KeyFigureText.Should().BeEmpty(); // lazy: not computed until load
        sut.ShowKeyFigure.Should().BeFalse();

        await sut.LoadKeyFigureAsync(DayBoundary.Utc);

        sut.KeyFigureText.Should().Be("×12");
        sut.ShowKeyFigure.Should().BeTrue();
    }

    [Fact]
    public async Task Action_zero_streak_shows_muted_x0_instead_of_hiding_the_chip()
    {
        // 2.1-bis (A13a): a row with no current streak used to hide the chip entirely and the
        // row read as "empty". Now it shows ×0, flagged zero so the view can mute it.
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: HabitType.Action), 0,
            new FakeHabitNodeService(), new FakePurgeService(),
            uiPrefs: null, streaks: new FakeStreakAggregator(), clock: new FakeClock());

        await sut.LoadKeyFigureAsync(DayBoundary.Utc);

        sut.KeyFigureText.Should().Be("×0");
        sut.ShowKeyFigure.Should().BeTrue();
        sut.IsKeyFigureZero.Should().BeTrue();
    }

    [Fact]
    public async Task Nonzero_streak_is_not_flagged_zero()
    {
        var aggregator = new FakeStreakAggregator();
        aggregator.Runs.Add(new StreakRun(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 12), 12, IsCurrent: true));
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: HabitType.Action), 0,
            new FakeHabitNodeService(), new FakePurgeService(),
            uiPrefs: null, streaks: aggregator, clock: new FakeClock());

        await sut.LoadKeyFigureAsync(DayBoundary.Utc);

        sut.IsKeyFigureZero.Should().BeFalse();
    }

    // ---- 2.1-bis: per-type strip style + normalized cell fractions ----

    [Theory]
    [InlineData(HabitType.Action, StripStyle.Squares)]
    [InlineData(HabitType.Counter, StripStyle.Bars)]
    [InlineData(HabitType.Resistance, StripStyle.Band)]
    [InlineData(HabitType.Journal, StripStyle.Dots)]
    [InlineData(HabitType.State, StripStyle.Ramp)]
    public void StripVisual_is_the_fixed_per_type_style(HabitType type, StripStyle expected)
    {
        var sut = new HomeRowViewModel(Sample(Guid.NewGuid(), type: type), 0,
            new FakeHabitNodeService(), new FakePurgeService());
        sut.StripVisual.Should().Be(expected);
    }

    [Fact]
    public void StripFractions_counter_bars_are_daily_value_over_period_max()
    {
        // Values (14d): 5 at index 10, 22 today (index 13). The strip keeps every loaded day (GIO-3): the fractions are
        // value/max of the 14 days, 5/22 and 1.0, zeros elsewhere.
        var values = new decimal?[14];
        values[10] = 5m; values[13] = 22m;
        var row = new HomeTreeRow(Guid.NewGuid(), null, "c", "#000000", HabitType.Counter, null, 0, false,
            PinScope.None, 0, false, ImmutableArray.Create(0, 0, 0, 1, 0, 0, 2), ImmutableArray<Guid>.Empty,
            CompletionsLast14Days: ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 2),
            ValuesLast14Days: ImmutableArray.Create(values));

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.StripFractions.Length.Should().Be(14);
        sut.StripFractions[10].Should().BeApproximately(5d / 22d, 0.001);
        sut.StripFractions[13].Should().Be(1d);
        sut.StripFractions[0].Should().Be(0d);
    }

    [Fact]
    public void StripFractions_action_squares_are_binary_from_counts()
    {
        var row = new HomeTreeRow(Guid.NewGuid(), null, "a", "#000000", HabitType.Action, null, 0, false,
            PinScope.None, 0, false, ImmutableArray.Create(0, 2, 0, 0, 1, 0, 0), ImmutableArray<Guid>.Empty,
            CompletionsLast14Days: ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 1, 0, 0));

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.StripFractions[8].Should().Be(1d);
        sut.StripFractions[9].Should().Be(0d);
        sut.StripFractions[11].Should().Be(1d);
    }

    [Fact]
    public void StripFractions_state_ramp_is_value_over_period_max()
    {
        var values = new decimal?[14];
        values[12] = 2m; values[13] = 4m;
        var row = new HomeTreeRow(Guid.NewGuid(), null, "s", "#000000", HabitType.State, null, 0, false,
            PinScope.None, 0, false, ImmutableArray.Create(0, 0, 0, 0, 0, 1, 1), ImmutableArray<Guid>.Empty,
            CompletionsLast14Days: ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1),
            ValuesLast14Days: ImmutableArray.Create(values));

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.StripFractions[12].Should().Be(0.5d);
        sut.StripFractions[13].Should().Be(1d);
        sut.StripFractions[0].Should().Be(0d);
    }

    [Fact]
    public void Every_type_has_the_full_strip()
    {
        var res = new HomeTreeRow(Guid.NewGuid(), null, "r", "#000000", HabitType.Resistance, null, 0, false,
            PinScope.None, 0, false, ImmutableArray.Create(0, 0, 0, 0, 0, 0, 0), ImmutableArray<Guid>.Empty,
            CompletionsLast14Days: ImmutableArray.Create(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14),
            AbstinenceStatus: Recordum.Core.Abstractions.Services.AbstinenceStatus.Abstaining,
            AbstinenceOpenSinceMs: new FakeClock().UtcNowMs);
        var resVm = new HomeRowViewModel(res, 0, new FakeHabitNodeService(), new FakePurgeService(),
            uiPrefs: null, streaks: null, clock: new FakeClock());

        resVm.StripLength.Should().Be(HomeStrip.Days14);
        resVm.StripCounts.Length.Should().Be(14);
        resVm.IsResistanceClock.Should().BeTrue();

        var counterVm = new HomeRowViewModel(CounterRow(Guid.NewGuid(), 1m, "x"), 0,
            new FakeHabitNodeService(), new FakePurgeService());
        // GIO-3: non più 7 per i tipi diversi dall'astinenza. La Home taglia alla larghezza, uguale per tutte le righe.
        counterVm.StripLength.Should().Be(HomeStrip.Days14);
        counterVm.StripCounts.Length.Should().Be(14);
    }

    [Fact]
    public void Counter_key_figure_uses_unit_symbol_instead_of_code()
    {
        var row = new HomeTreeRow(
            Guid.NewGuid(), null, "c", "#000000", HabitType.Counter, null, 0, false,
            PinScope.None, 0, false, ImmutableArray.Create(0, 0, 0, 0, 0, 0, 1), ImmutableArray<Guid>.Empty,
            TodayCounterTotal: 2m,
            TodayCounterUnitCode: "hours",
            TodayCounterUnitSymbol: "h",
            TodayCounterUnitName: "Hours",
            TodayCounterUnitIsOfficial: true);

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService());

        sut.KeyFigureText.Should().Be("2 h");
    }

    [Fact]
    public void Free_row_uses_last_seen_key_figure_and_formats_relative_days_and_date()
    {
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        var prevUi = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture =
            System.Globalization.CultureInfo.GetCultureInfo("it-IT");
        try
        {
            var clock = new FakeClock(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));
            var boundary = new DayBoundary(TimeZoneInfo.Utc, new TimeOnly(5, 0));

            HomeRowViewModel Make(DateTime? lastAt, HabitType type = HabitType.Action)
            {
                var row = Sample(Guid.NewGuid(), type: type) with
                {
                    IsFreeSchedule = true,
                    LastCompletionAt = lastAt,
                    HabitDay = boundary,
                };
                return new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService(), clock: clock);
            }

            var never = Make(null);
            never.KeyFigureKind.Should().Be(KeyFigureKind.LastSeen);
            never.KeyFigureText.Should().Be("mai");
            never.IsKeyFigureZero.Should().BeFalse();

            // 20/11 alle 02:00 UTC con reset alle 05:00 appartiene al 19/11 ("ieri"), non a oggi.
            Make(new DateTime(2026, 11, 20, 2, 0, 0, DateTimeKind.Utc)).KeyFigureText.Should().Be("ieri");
            Make(new DateTime(2026, 11, 20, 6, 0, 0, DateTimeKind.Utc)).KeyFigureText.Should().Be("oggi");
            Make(new DateTime(2026, 11, 17, 12, 0, 0, DateTimeKind.Utc)).KeyFigureText.Should().Be("3 giorni fa");
            Make(new DateTime(2026, 11, 12, 12, 0, 0, DateTimeKind.Utc)).KeyFigureText.Should().Be("12 nov");

            // Un contatore Libero a zero non scolorisce.
            var freeCounter = Make(null, HabitType.Counter);
            freeCounter.KeyFigureKind.Should().Be(KeyFigureKind.CounterTotal);
            freeCounter.IsKeyFigureZero.Should().BeFalse();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
            System.Globalization.CultureInfo.CurrentUICulture = prevUi;
        }
    }

    [Fact]
    public void Session_row_summary_and_live_clock()
    {
        var prevCulture = System.Globalization.CultureInfo.CurrentCulture;
        var prevUi = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture =
            System.Globalization.CultureInfo.GetCultureInfo("it-IT");
        try
        {
            var baseRow = Sample(Guid.NewGuid(), type: HabitType.Counter) with { HasSessionTimer = true };

            var zero = new HomeRowViewModel(baseRow with { TodaySessionCount = 0, TodaySessionSeconds = 0 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            zero.KeyFigureKind.Should().Be(KeyFigureKind.SessionsToday);
            zero.KeyFigureText.Should().Be("0");
            zero.IsKeyFigureZero.Should().BeTrue();
            zero.IsSessionClock.Should().BeFalse();

            var oneNoDur = new HomeRowViewModel(baseRow with { TodaySessionCount = 1, TodaySessionSeconds = 0 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            oneNoDur.KeyFigureText.Should().Be("1");
            oneNoDur.IsKeyFigureZero.Should().BeFalse();

            var three = new HomeRowViewModel(baseRow with { TodaySessionCount = 3, TodaySessionSeconds = 4 * 3600 + 10 * 60 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            three.KeyFigureText.Should().Be("3 · 4 h 10");

            var exactHour = new HomeRowViewModel(baseRow with { TodaySessionCount = 1, TodaySessionSeconds = 2 * 3600 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            exactHour.KeyFigureText.Should().Be("1 · 2 h");

            var short40 = new HomeRowViewModel(baseRow with { TodaySessionCount = 2, TodaySessionSeconds = 40 * 60 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            short40.KeyFigureText.Should().Be("2 · 40 min");

            var secs14 = new HomeRowViewModel(baseRow with { TodaySessionCount = 1, TodaySessionSeconds = 14 }, 0,
                new FakeHabitNodeService(), new FakePurgeService());
            secs14.KeyFigureText.Should().Be("1 · 14 s");

            var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 10, 0, 0, TimeSpan.Zero));
            var startMs = clock.UtcNowMs;
            // Avanza di 42m 17s netti (con 10s di pausa accumulata → 42m 27s reali).
            clock.Advance(TimeSpan.FromSeconds(42 * 60 + 17 + 10));
            var running = new HomeRowViewModel(
                baseRow with
                {
                    IsSessionTimerRunning = true,
                    SessionTimerStartedAtMs = startMs,
                    SessionTimerAccumulatedPausedMs = 10_000,
                    SessionTimerPausedAtMs = null,
                },
                0, new FakeHabitNodeService(), new FakePurgeService(), clock: clock);
            running.KeyFigureText.Should().Be("● 42:17");
            running.IsSessionClock.Should().BeTrue();

            clock.Advance(TimeSpan.FromSeconds(3));
            running.RefreshClock();
            running.KeyFigureText.Should().Be("● 42:20");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = prevCulture;
            System.Globalization.CultureInfo.CurrentUICulture = prevUi;
        }
    }

    [Fact]
    public void Paused_session_timer_does_not_tick()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 10, 0, 0, TimeSpan.Zero));
        var startMs = clock.UtcNowMs;
        var pausedAtMs = startMs + 90_000;
        clock.Advance(TimeSpan.FromMinutes(10));
        var row = Sample(Guid.NewGuid(), type: HabitType.Counter) with
        {
            HasSessionTimer = true,
            IsSessionTimerRunning = false,
            SessionTimerStartedAtMs = startMs,
            SessionTimerAccumulatedPausedMs = 15_000,
            SessionTimerPausedAtMs = pausedAtMs,
        };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService(), clock: clock);

        sut.KeyFigureText.Should().Be("● 1:15");
        sut.IsSessionClock.Should().BeFalse();

        clock.Advance(TimeSpan.FromMinutes(5));
        sut.RefreshClock();
        sut.KeyFigureText.Should().Be("● 1:15");
    }

    // TEL5-13: la riga a sessioni sposta il +1 sulla cella di oggi e lascia il solo ▶/■ nella colonna a destra.
    [Fact]
    public void Quick_action_and_today_increment_visibility_follow_row_kind_and_day()
    {
        var selector = new QuickActionHandlerSelector([]);

        var noSelector = new HomeRowViewModel(Sample(Guid.NewGuid(), type: HabitType.Action), 0,
            new FakeHabitNodeService(), new FakePurgeService());
        noSelector.ShowQuickLogButton.Should().BeFalse();
        noSelector.ShowTodayIncrement.Should().BeFalse();

        var normal = new HomeRowViewModel(Sample(Guid.NewGuid(), type: HabitType.Action), 0,
            new FakeHabitNodeService(), new FakePurgeService());
        normal.AttachQuickActionSelector(selector);
        normal.ShowQuickLogButton.Should().BeTrue();
        normal.ShowTodayIncrement.Should().BeFalse();
        normal.ShowSessionToggle.Should().BeFalse();

        var sessionRow = Sample(Guid.NewGuid(), type: HabitType.Counter) with { HasSessionTimer = true };
        var sessionToday = new HomeRowViewModel(sessionRow, 0, new FakeHabitNodeService(), new FakePurgeService());
        sessionToday.AttachQuickActionSelector(selector);
        sessionToday.ShowQuickLogButton.Should().BeFalse();
        sessionToday.ShowTodayIncrement.Should().BeTrue();
        sessionToday.ShowSessionToggle.Should().BeTrue();

        var sessionPast = new HomeRowViewModel(sessionRow, 0, new FakeHabitNodeService(), new FakePurgeService())
            { RecordDay = new DateOnly(2026, 5, 20) };
        sessionPast.AttachQuickActionSelector(selector);
        sessionPast.ShowQuickLogButton.Should().BeTrue();
        sessionPast.ShowTodayIncrement.Should().BeFalse();
        sessionPast.ShowSessionToggle.Should().BeFalse();
    }

    [Fact]
    public void TodayIncrementIsEmpty_reflects_today_session_count()
    {
        var baseRow = Sample(Guid.NewGuid(), type: HabitType.Counter) with { HasSessionTimer = true };

        var empty = new HomeRowViewModel(baseRow with { TodaySessionCount = 0 }, 0,
            new FakeHabitNodeService(), new FakePurgeService());
        empty.TodayIncrementIsEmpty.Should().BeTrue();

        var withSessions = new HomeRowViewModel(baseRow with { TodaySessionCount = 2 }, 0,
            new FakeHabitNodeService(), new FakePurgeService());
        withSessions.TodayIncrementIsEmpty.Should().BeFalse();

        // Striscia nascosta da Configura: niente cella sotto, quindi «+» centrato anche con sessioni (review 2026-12-14).
        var noStrip = new HomeRowViewModel(baseRow with { TodaySessionCount = 2 }, 0,
            new FakeHabitNodeService(), new FakePurgeService(), uiPrefs: new HabitUiPrefs { Strip = HomeStrip.None });
        noStrip.TodayIncrementIsEmpty.Should().BeTrue();
    }

    // TEL5-11: sotto l'ora m:ss, da un'ora in su XhMM.
    [Theory]
    [InlineData(42, "● 0:42")]
    [InlineData(42 * 60 + 17, "● 42:17")]
    [InlineData(3600 + 5 * 60, "● 1h05")]
    public void Session_clock_uses_short_format_under_and_over_one_hour(int elapsedSeconds, string expected)
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 10, 0, 0, TimeSpan.Zero));
        var startMs = clock.UtcNowMs;
        clock.Advance(TimeSpan.FromSeconds(elapsedSeconds));
        var row = Sample(Guid.NewGuid(), type: HabitType.Counter) with
        {
            HasSessionTimer = true,
            IsSessionTimerRunning = true,
            SessionTimerStartedAtMs = startMs,
        };

        var sut = new HomeRowViewModel(row, 0, new FakeHabitNodeService(), new FakePurgeService(), clock: clock);

        sut.KeyFigureText.Should().Be(expected);
    }
}
