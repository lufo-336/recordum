using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Services.Aggregators;
using Recordum.Data.Services.Evaluators;
using Recordum.Data.Services.Policies;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Integration.Aggregators;

public sealed class SchedulingAwareStreakAggregatorTests
{
    private static readonly TimeZoneInfo Plus2 =
        TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    private static async Task<(DbFixture fx, SchedulingAwareStreakAggregator aggr, Guid habitId)> SeedAsync(
        ScheduleType st, StreakMode sm, StreakRecovery sr, DateOnly created, int? weeklyTarget = null, string? days = null, int? everyX = null)
    {
        var clock = new FakeClock(new DateTimeOffset(created.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
        var fx = new DbFixture(clock);

        // Seed habit directly so CreatedAt reflects FakeClock value via the timestamp interceptor.
        var habitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode
            {
                Id = habitId,
                NodeType = NodeType.Habit,
                HabitType = HabitType.Action,
                Name = "h",
            });
            await db.SaveChangesAsync();
        }

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        await configs.UpsertAsync(habitId, c =>
        {
            c.ScheduleType = st;
            c.StreakMode = sm;
            c.StreakRecovery = sr;
            if (weeklyTarget is { } wt) c.ScheduleWeeklyTarget = wt;
            if (days is not null) c.ScheduleDaysJson = days;
            if (everyX is { } x) c.ScheduleEveryXDays = x;
        });

        var aggr = BuildAggregator(fx, configs);
        return (fx, aggr, habitId);
    }

    private static SchedulingAwareStreakAggregator BuildAggregator(DbFixture fx, IHabitConfigService configs)
    {
        var nodes = new HabitNodeService(
            fx.Factory, fx.Clock, fx.PluginContext, NullLogger<HabitNodeService>.Instance, new RecordingEventBus());
        var completions = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        var pauses = new StreakPauseService(
            fx.Factory, fx.Clock, NullLogger<StreakPauseService>.Instance);
        var scheduler = new ScheduleEvaluator();
        var dailyEval = new DailyStreakModeEvaluator();
        var weeklyEval = new WeeklyStreakModeEvaluator();
        var occEval = new OccurrencesStreakModeEvaluator();
        var bothEval = new BothStreakModeEvaluator(dailyEval, weeklyEval);
        var noneRec = new NoneStreakRecoveryPolicy();
        var graceRec = new GraceDayStreakRecoveryPolicy();
        var manualRec = new ManualStreakRecoveryPolicy();
        var retroRec = new RetroactiveStreakRecoveryPolicy();
        var abstinence = new AbstinenceService(fx.Factory, fx.Clock, new RecordingEventBus(), fx.ResetTimes);
        return new SchedulingAwareStreakAggregator(
            nodes, configs, completions, pauses, scheduler,
            dailyEval, weeklyEval, occEval, bothEval,
            noneRec, graceRec, manualRec, retroRec, abstinence, fx.Clock, fx.ResetTimes,
            new GroupHistoryQueryService(fx.Factory, fx.Clock, fx.ResetTimes, new ScheduleEvaluator()));
    }

    /// <summary>Seeds a daily habit (default schedule/mode/recovery) with CreatedAt = createdUtc,
    /// restoring the fixture's clock afterward so it doesn't leak into the caller's "now".</summary>
    private static async Task<Guid> SeedDailyHabitAsync(DbFixture fx, DateTimeOffset createdUtc)
    {
        var clock = (FakeClock)fx.Clock;
        var original = clock.UtcNow;
        clock.Set(createdUtc);

        var habitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode
            {
                Id = habitId,
                NodeType = NodeType.Habit,
                HabitType = HabitType.Action,
                Name = "h",
            });
            await db.SaveChangesAsync();
        }

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        await configs.UpsertAsync(habitId, c =>
        {
            c.ScheduleType = ScheduleType.Daily;
            c.StreakMode = StreakMode.Daily;
            c.StreakRecovery = StreakRecovery.None;
        });

        clock.Set(original);
        return habitId;
    }

    /// <summary>Records a single completion at the given instant (not via a day pattern).</summary>
    private static async Task RecordAtAsync(DbFixture fx, Guid habitId, DateTimeOffset at)
    {
        var svc = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        await svc.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = at.UtcDateTime,
            CompletedAtMs = at.ToUnixTimeMilliseconds(),
            IsRetroactive = false,
        });
    }

    /// <summary>Una lettera per giorno: X fatto quel giorno, L registrato dopo.</summary>
    private static async Task SeedCompletionsAsync(DbFixture fx, Guid habitId, DateOnly start, string pattern)
    {
        var svc = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] is not ('X' or 'L')) continue;
            var d = start.AddDays(i).ToDateTime(new TimeOnly(10, 0));
            await svc.RecordAsync(new Old.Completion
            {
                HabitNodeId = habitId,
                CompletedAt = d,
                CompletedAtMs = new DateTimeOffset(d, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                IsRetroactive = pattern[i] == 'L',
            });
        }
    }

    [Fact]
    public async Task A_completion_just_after_local_midnight_counts_for_the_new_day()
    {
        // Habit giornaliero creato il 17. Registrazione unica alle 22:30Z del 18 = 19 alle 00:30 locali.
        // In UTC quella registrazione cadeva il 18 e il 19 risultava mancato: la serie si spezzava.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 19, 6, 0, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = await SeedDailyHabitAsync(fx, createdUtc: new DateTimeOffset(2026, 8, 17, 6, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 18, 22, 30, 0, TimeSpan.Zero));

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        var runs = await BuildAggregator(fx, configs).GetHistoryAsync(
            habitId, new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 19));

        runs.Should().ContainSingle().Which.End.Should().Be(new DateOnly(2026, 8, 19));
    }

    [Fact]
    public async Task With_a_04_00_reset_a_late_night_completion_still_counts_for_the_day_before()
    {
        // Chi si corica tardi: registra all'01:30 locale del 19 (23:30Z del 18) con reset 04:00 → è ancora il 18.
        // È il caso d'uso che rende reset_time una promessa, non una decorazione.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 19, 6, 0, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = await SeedDailyHabitAsync(fx, createdUtc: new DateTimeOffset(2026, 8, 17, 6, 0, 0, TimeSpan.Zero));
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            var node = await db.HabitNodes.FirstAsync(n => n.Id == habitId);
            node.ResetTime = new TimeOnly(4, 0);
            await db.SaveChangesAsync();
        }
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 18, 23, 30, 0, TimeSpan.Zero));

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        var runs = await BuildAggregator(fx, configs).GetHistoryAsync(
            habitId, new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 19));

        runs.Should().ContainSingle().Which.End.Should().Be(new DateOnly(2026, 8, 18));
    }

    [Fact]
    public async Task A_habit_created_after_local_midnight_does_not_count_the_previous_local_day()
    {
        // CreatedAt = 2026-08-17T22:30Z = 18 alle 00:30 locali. Il 17 è prima della nascita
        // dell'abitudine, quindi non è programmato e la sua registrazione non apre la serie.
        // In UTC la nascita cadeva il 17 e quel giorno entrava nella serie: Start 17, lunghezza 3.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 19, 6, 0, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = await SeedDailyHabitAsync(fx, createdUtc: new DateTimeOffset(2026, 8, 17, 22, 30, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 17, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 19, 10, 0, 0, TimeSpan.Zero));

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        var runs = await BuildAggregator(fx, configs).GetHistoryAsync(
            habitId, new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 19));

        var run = runs.Should().ContainSingle().Subject;
        run.Start.Should().Be(new DateOnly(2026, 8, 18));
        run.Length.Should().Be(2);
    }

    [Fact]
    public async Task A_run_is_not_current_when_the_local_today_has_already_moved_on()
    {
        // Serie chiusa il 18. Orologio alle 22:30Z del 19 = 20 alle 00:30 locali: "oggi" è il 20,
        // quindi il 18 è vecchio di due giorni e la serie non è più quella corrente.
        // In UTC "oggi" era ancora il 19 e la serie risultava corrente.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 19, 22, 30, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = await SeedDailyHabitAsync(fx, createdUtc: new DateTimeOffset(2026, 8, 15, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 17, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero));

        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        var runs = await BuildAggregator(fx, configs).GetHistoryAsync(
            habitId, new DateOnly(2026, 8, 17), new DateOnly(2026, 8, 18));

        runs.Should().ContainSingle().Which.IsCurrent.Should().BeFalse();
    }

    [Fact]
    public async Task A_manual_break_marked_after_local_midnight_breaks_on_the_new_day()
    {
        // StreakBrokenAt = 2026-08-18T22:30Z = 19 alle 00:30 locali. Il 18 (mancato) non spezza
        // ancora, quindi il 19 riprende la stessa serie: una sola run 16→19 lunga 3.
        // In UTC la rottura cadeva il 18: la serie si spezzava lì e il 19 ne apriva una seconda.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 20, 6, 0, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = await SeedDailyHabitAsync(fx, createdUtc: new DateTimeOffset(2026, 8, 15, 10, 0, 0, TimeSpan.Zero));

        // La config va scritta all'istante di creazione: un upsert successivo lascerebbe uno snapshot
        // storico che copre i giorni misurati, e Project() non porta StreakBrokenAt (escluso dallo
        // storico) — la rottura manuale sparirebbe proprio dai giorni che il test guarda.
        var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
        clock.Set(new DateTimeOffset(2026, 8, 15, 10, 0, 0, TimeSpan.Zero));
        await configs.UpsertAsync(habitId, c =>
        {
            c.StreakRecovery = StreakRecovery.Manual;
            c.StreakBrokenAt = new DateTime(2026, 8, 18, 22, 30, 0, DateTimeKind.Utc);
        });
        clock.Set(new DateTimeOffset(2026, 8, 20, 6, 0, 0, TimeSpan.Zero));

        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 16, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 17, 10, 0, 0, TimeSpan.Zero));
        await RecordAtAsync(fx, habitId, new DateTimeOffset(2026, 8, 19, 10, 0, 0, TimeSpan.Zero));

        var runs = await BuildAggregator(fx, configs).GetHistoryAsync(
            habitId, new DateOnly(2026, 8, 15), new DateOnly(2026, 8, 19));

        var run = runs.Should().ContainSingle().Subject;
        run.Start.Should().Be(new DateOnly(2026, 8, 16));
        run.End.Should().Be(new DateOnly(2026, 8, 19));
        run.Length.Should().Be(3);
    }

    [Fact]
    public async Task Daily_None_continuous_run_returns_one_run()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(5, r.Length);
            Assert.Equal(new DateOnly(2026, 4, 1), r.Start);
            Assert.Equal(new DateOnly(2026, 4, 5), r.End);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Daily_None_gap_closes_run_and_starts_new_one()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XX.XX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.Equal(2, runs.Count);
            Assert.Equal(2, runs[0].Length);
            Assert.Equal(StreakBreakReason.Missed, runs[0].BreakReason);
            Assert.Equal(2, runs[1].Length);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Empty_history_returns_empty()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.Empty(runs);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task WeeklyMode_TargetMet_CountsOneWeek()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, new DateOnly(2026, 4, 6) /* Monday */,
            weeklyTarget: 3);
        try
        {
            // 3 completions Mon/Wed/Fri
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 6), "X.X.X..");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 12) /* Sunday */);
            var r = Assert.Single(runs);
            Assert.Equal(1, r.Length); // 1 week
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task WeeklyMode_TargetMissed_Breaks()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, new DateOnly(2026, 4, 6),
            weeklyTarget: 3);
        try
        {
            // only 2 completions — target unmet
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 6), "X.X....");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 12));
            Assert.Empty(runs); // no week ever counted
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task OccurrencesMode_GapDoesNotBreak()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Occurrences, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "X..X.X..");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(3, r.Length);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task BothMode_DailyMissBreaksEvenIfWeeklyMet()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Both, StreakRecovery.None, new DateOnly(2026, 4, 6),
            weeklyTarget: 3);
        try
        {
            // Daily but with a Tuesday gap
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 6), "X.XXXXX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 12));
            Assert.Equal(2, runs.Count);
            Assert.Equal(StreakBreakReason.Missed, runs[0].BreakReason);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task GraceDay_AbsorbsOneMissPerWindow()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.GraceDay, new DateOnly(2026, 4, 1));
        try
        {
            // 10 days: 1 miss on day 3 should be absorbed.
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XX.XXXXXXX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(9, r.Length); // 9 completed days
            Assert.Equal(1, r.RecoveriesUsed);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task GraceDay_SecondMissInWindowBreaks()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.GraceDay, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "X.X.XXXX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.True(runs.Count >= 2);
            Assert.Equal(StreakBreakReason.Missed, runs[0].BreakReason);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Retroactive_BackfillReopensRun()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.Retroactive, new DateOnly(2026, 4, 1));
        try
        {
            // 4 completions; day 3 is retroactive backfill — counts even though it's "added later"
            var completions = new CompletionService(
                fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
            DateTime At(int i) => new DateOnly(2026, 4, 1).AddDays(i).ToDateTime(new TimeOnly(10, 0));
            long Ms(DateTime t) => new DateTimeOffset(t, TimeSpan.Zero).ToUnixTimeMilliseconds();
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(0), CompletedAtMs = Ms(At(0)), IsRetroactive = false });
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(1), CompletedAtMs = Ms(At(1)), IsRetroactive = false });
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(2), CompletedAtMs = Ms(At(2)), IsRetroactive = true });
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(3), CompletedAtMs = Ms(At(3)), IsRetroactive = false });

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(4, r.Length);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Retroactive_BackfillIgnoredWhenRecoveryNone()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            var completions = new CompletionService(
                fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
            DateTime At(int i) => new DateOnly(2026, 4, 1).AddDays(i).ToDateTime(new TimeOnly(10, 0));
            long Ms(DateTime t) => new DateTimeOffset(t, TimeSpan.Zero).ToUnixTimeMilliseconds();
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(0), CompletedAtMs = Ms(At(0)), IsRetroactive = false });
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(1), CompletedAtMs = Ms(At(1)), IsRetroactive = false });
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(2), CompletedAtMs = Ms(At(2)), IsRetroactive = true }); // ignored
            await completions.RecordAsync(new Old.Completion { HabitNodeId = habitId, CompletedAt = At(3), CompletedAtMs = Ms(At(3)), IsRetroactive = false });

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.Equal(2, runs.Count); // broke at day 3, restarted day 4
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Manual_StreakBrokenAt_ClosesAtCorrectDay()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.Manual, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXX");

            // Advance clock to Apr 6 BEFORE MarkBrokenAsync so StreakBrokenAt is persisted as Apr 6.
            ((FakeClock)fx.Clock).Set(new DateTimeOffset(new DateOnly(2026, 4, 6).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
            var streaks = new StreakService(configs, fx.Clock);
            await streaks.MarkBrokenAsync(habitId);

            var aggr2 = BuildAggregator(fx, configs);
            var runs = await aggr2.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(5, r.Length);
            Assert.Equal(StreakBreakReason.Manual, r.BreakReason);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Manual_WithoutBrokenAt_RunStaysOpenAcrossMisses()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.Manual, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XX..XX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(4, r.Length);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Pause_DuringRun_ExtendsButDoesNotIncrement()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            // 5 done, 3-day gap, 5 done — total 13 days.
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXX...XXXXX");
            var pauses = new StreakPauseService(
                fx.Factory, fx.Clock, NullLogger<StreakPauseService>.Instance);
            await pauses.StartAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 8), null);

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(10, r.Length); // 5 + 5 completion days
            Assert.Equal(new DateOnly(2026, 4, 13), r.End);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Pause_OverlapsMiss_DoesNotConsumeRecovery()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.GraceDay, new DateOnly(2026, 4, 1));
        try
        {
            // 5 done, 1 missing but paused, 5 done — grace day NOT consumed because pause absorbed the gap.
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXX.XXXXX");
            var pauses = new StreakPauseService(
                fx.Factory, fx.Clock, NullLogger<StreakPauseService>.Instance);
            await pauses.StartAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 6), null);

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(10, r.Length);
            Assert.Equal(0, r.RecoveriesUsed);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task ConfigChange_MidRun_DoesNotBreakRun()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXXXXXXX");

            // Advance clock and switch ScheduleType mid-run.
            ((FakeClock)fx.Clock).Set(new DateTimeOffset(
                new DateOnly(2026, 4, 6).ToDateTime(new TimeOnly(0, 0)), TimeSpan.Zero));
            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
            await configs.UpsertAsync(habitId, c =>
            {
                c.ScheduleType = ScheduleType.WeeklyX;
                c.ScheduleWeeklyTarget = 3;
            });

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.NotEmpty(runs);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task IsCurrent_True_When_Run_Ends_Today()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 26));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 26), "XXXXX");
            ((FakeClock)fx.Clock).Set(new DateTimeOffset(
                new DateOnly(2026, 4, 30).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 26), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.True(r.IsCurrent);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task IsCurrent_False_When_Run_Ended_Three_Days_Ago()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXXXX....");
            ((FakeClock)fx.Clock).Set(new DateTimeOffset(
                new DateOnly(2026, 4, 10).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 10));
            Assert.False(runs[0].IsCurrent);
        }
        finally { await fx.DisposeAsync(); }
    }

    /// <summary>Il periodo in corso com'è <paramref name="now"/>, e quanti ce ne sono in tutto.</summary>
    private static async Task<(int Current, int Runs)> CurrentAsync(DbFixture fx, SchedulingAwareStreakAggregator aggr, Guid habitId, DateOnly from, DateTime now)
    {
        ((FakeClock)fx.Clock).Set(new DateTimeOffset(now, TimeSpan.Zero));
        var runs = await aggr.GetHistoryAsync(habitId, from, DateOnly.FromDateTime(now));
        return (runs.SingleOrDefault(r => r.IsCurrent)?.Length ?? 0, runs.Count);
    }

    /// <summary>Alle nove di mattina i giorni di fila sono quelli di ieri: oggi non è ancora perso, e domani, se non
    /// l'ha fatta, sì. Prima bastava aprire l'app prima di averla fatta per leggere «0».</summary>
    [Fact]
    public async Task A_day_still_going_is_not_a_missed_day()
    {
        var first = new DateOnly(2026, 4, 1);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, first);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, first, "XXXX");

        Assert.Equal((4, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, 5, 9, 0, 0)));
        Assert.Equal((0, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, 6, 9, 0, 0)));
        await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 5), "X");
        Assert.Equal((5, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, 5, 22, 0, 0)));
    }

    /// <summary>Lunedì, mercoledì e venerdì: la domenica non si doveva fare niente, e i giorni di fila restano.</summary>
    [Fact]
    public async Task Days_off_do_not_end_the_run()
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.SpecificDays, StreakMode.Daily, StreakRecovery.None, monday, days: """["Mon","Wed","Fri"]""");
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "X.X.X");

        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 12, 9, 0, 0)));   // domenica
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 13, 9, 0, 0)));   // lunedì, ancora da fare
        Assert.Equal((0, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 14, 9, 0, 0)));   // martedì, lunedì saltato
    }

    /// <summary>A settimane: la settimana in corso non è persa finché non finisce, e vale appena ha il numero che chiede.</summary>
    [Fact]
    public async Task The_week_still_going_counts_as_soon_as_it_is_done_and_never_breaks_before_it_ends()
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, monday, weeklyTarget: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "X.X.X..X.X.X..X.X");   // due settimane intere, poi lunedì e mercoledì

        Assert.Equal((2, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 23, 9, 0, 0)));   // giovedì
        Assert.Equal((2, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 26, 9, 0, 0)));   // domenica mattina, ne manca una
        Assert.Equal((0, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 27, 9, 0, 0)));   // lunedì: la settimana è finita con due
        await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 24), "X");
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 24, 20, 0, 0)));  // venerdì, fatta la terza
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 25, 9, 0, 0)));   // sabato, non raddoppia
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 28, 9, 0, 0)));   // martedì dopo
    }

    /// <summary>La settimana in cui un'abitudine nasce chiede solo la sua parte: chi comincia di giovedì con «tre volte a settimana»
    /// e ne fa due su quattro giorni ha una settimana, non zero.</summary>
    [Theory]
    [InlineData(9, "X.X.", 1)]     // giovedì: due volte bastano
    [InlineData(9, "X...", 0)]     // e una no
    [InlineData(11, "X.", 1)]      // sabato: una
    [InlineData(12, "X", 1)]       // domenica
    [InlineData(12, ".", 0)]       // domenica senza farla: niente da contare, e niente di perso
    public async Task The_week_a_habit_is_born_is_a_week_when_it_has_its_part(int day, string pattern, int weeks)
    {
        var born = new DateOnly(2026, 4, day);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, born, weeklyTarget: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, born, pattern);
        Assert.Equal((weeks, weeks), await CurrentAsync(fx, aggr, habitId, born, new DateTime(2026, 4, 13, 9, 0, 0)));   // lunedì
        await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 13), "XXX");
        Assert.Equal((weeks + 1, 1), await CurrentAsync(fx, aggr, habitId, born, new DateTime(2026, 4, 20, 9, 0, 0)));   // e il lunedì dopo
    }

    /// <summary>Contando anche i giorni, la domenica della prima settimana non interrompe chi li ha fatti tutti.</summary>
    [Fact]
    public async Task Counting_both_the_first_sunday_does_not_break_who_did_every_day()
    {
        var saturday = new DateOnly(2026, 4, 11);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.Daily, StreakMode.Both, StreakRecovery.None, saturday, weeklyTarget: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, saturday, "XXX");
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, saturday, new DateTime(2026, 4, 13, 20, 0, 0)));
    }

    /// <summary>La Home legge l'ultimo anno, che comincia un giorno qualsiasi: la settimana tagliata conta anche quello che è
    /// stato fatto prima del taglio.</summary>
    [Fact]
    public async Task A_window_that_opens_midweek_knows_what_was_done_before()
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, monday, weeklyTarget: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "XXX....XXX....");
        var run = Assert.Single(await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 9), new DateOnly(2026, 4, 19)));
        Assert.Equal(2, run.Length);
    }

    /// <summary>Contando sia i giorni sia le settimane il numero sono giorni: la settimana raggiunta prima non ne aggiunge uno di passaggio.</summary>
    [Fact]
    public async Task Counting_both_a_week_reached_early_adds_no_passing_day()
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.SpecificDays, StreakMode.Both, StreakRecovery.None, monday, weeklyTarget: 3, days: """["Mon","Wed","Fri"]""");
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "X.X.X");

        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 10, 20, 0, 0)));
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 11, 9, 0, 0)));   // sabato: giorno libero
    }

    /// <summary>Chi sceglie «vale anche registrato dopo» lo sceglie anche per le settimane: lì una registrazione tardiva non contava mai.</summary>
    [Theory]
    [InlineData(StreakMode.Weekly, StreakRecovery.Retroactive, 2)]
    [InlineData(StreakMode.Weekly, StreakRecovery.None, 0)]
    [InlineData(StreakMode.Both, StreakRecovery.Retroactive, 6)]
    public async Task A_late_record_completes_its_week_when_late_records_count(StreakMode mode, StreakRecovery recovery, int current)
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.SpecificDays, mode, recovery, monday, weeklyTarget: 3, days: """["Mon","Wed","Fri"]""");
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "X.X.X..X.L.X");
        Assert.Equal((current, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 20, 9, 0, 0)));   // il lunedì dopo
    }

    /// <summary>Le registrazioni aggiunte a giorni di prima della creazione contano come le altre aggiunte dopo: solo per chi l'ha
    /// scelto. Le altre cifre partono già da lì.</summary>
    [Theory]
    [InlineData(StreakMode.Daily, StreakRecovery.Retroactive, 5)]
    [InlineData(StreakMode.Daily, StreakRecovery.None, 2)]
    [InlineData(StreakMode.Occurrences, StreakRecovery.Retroactive, 5)]
    [InlineData(StreakMode.Weekly, StreakRecovery.Retroactive, 2)]
    [InlineData(StreakMode.Weekly, StreakRecovery.None, 1)]
    public async Task Days_added_before_the_habit_was_created_count_for_who_chose_it(StreakMode mode, StreakRecovery recovery, int current)
    {
        // Creata sabato 11; aggiunti mercoledì, giovedì e venerdì. La settimana dopo le ha fatte tutte e tre lunedì e martedì.
        var first = new DateOnly(2026, 4, 8);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.Daily, mode, recovery, first.AddDays(3), weeklyTarget: 2);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, first, mode == StreakMode.Weekly ? "LLL..XX" : "LLLXX");
        Assert.Equal((current, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, mode == StreakMode.Weekly ? 14 : 12, 20, 0, 0)));
    }

    /// <summary>«Ogni 3 giorni» si conta dal primo giorno dell'abitudine, come nella percentuale e nel gruppo: contando dalla creazione,
    /// chi era puntuale restava a zero.</summary>
    [Fact]
    public async Task Every_few_days_is_counted_from_the_first_record()
    {
        var first = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.EveryXDays, StreakMode.Daily, StreakRecovery.None, first.AddDays(2), everyX: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, first, "L..X..X..X");
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, 15, 20, 0, 0)));
    }

    /// <summary>Una registrazione aggiunta che non conta non rende più lunga la settimana in cui l'abitudine nasce: nata di venerdì,
    /// chiede solo la parte dei giorni che restano.</summary>
    [Fact]
    public async Task A_day_added_before_does_not_ask_more_of_the_first_week()
    {
        var monday = new DateOnly(2026, 4, 6);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, monday.AddDays(4), weeklyTarget: 3);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, monday, "L....X");
        Assert.Equal((1, 1), await CurrentAsync(fx, aggr, habitId, monday, new DateTime(2026, 4, 13, 9, 0, 0)));
    }

    /// <summary>«Manuale»: finché non lo dici tu, i giorni di fila non finiscono. «A occorrenze»: i giorni vuoti non contano.</summary>
    [Theory]
    [InlineData(StreakMode.Daily, StreakRecovery.Manual)]
    [InlineData(StreakMode.Occurrences, StreakRecovery.None)]
    public async Task A_run_that_nothing_has_closed_is_still_the_current_one(StreakMode mode, StreakRecovery recovery)
    {
        var first = new DateOnly(2026, 4, 1);
        var (fx, aggr, habitId) = await SeedAsync(ScheduleType.Daily, mode, recovery, first);
        await using var _ = fx;
        await SeedCompletionsAsync(fx, habitId, first, "XX.X");
        Assert.Equal((3, 1), await CurrentAsync(fx, aggr, habitId, first, new DateTime(2026, 4, 20, 9, 0, 0)));
    }

    [Fact]
    public async Task ResetTimeCascade_AppliesViaHabitOverride()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            // Set the habit's reset time directly via EF (no service ctor change needed).
            await using (var db = await fx.Factory.CreateDbContextAsync())
            {
                var node = await db.HabitNodes.FirstAsync(n => n.Id == habitId);
                node.ResetTime = new TimeOnly(4, 0);
                await db.SaveChangesAsync();
            }
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXX");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            var r = Assert.Single(runs);
            Assert.Equal(3, r.Length);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Group_returns_empty()
    {
        var fx = new DbFixture();
        try
        {
            var groupId = Guid.NewGuid();
            await using (var db = await fx.Factory.CreateDbContextAsync())
            {
                db.HabitNodes.Add(new HabitNode
                {
                    Id = groupId,
                    NodeType = NodeType.Group,
                    Name = "g",
                });
                await db.SaveChangesAsync();
            }

            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
            var aggr = BuildAggregator(fx, configs);
            var runs = await aggr.GetHistoryAsync(groupId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30));
            Assert.Empty(runs);
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task NoConfig_FallsBackToDefaultDaily()
    {
        // F0-2a: A habit with no HabitConfig row should be treated as a default daily habit.
        var clock = new FakeClock(new DateTimeOffset(new DateOnly(2026, 4, 1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
        var fx = new DbFixture(clock);

        try
        {
            // Create habit WITHOUT calling configs.UpsertAsync (no config row).
            var habitId = Guid.NewGuid();
            await using (var db = await fx.Factory.CreateDbContextAsync())
            {
                db.HabitNodes.Add(new HabitNode
                {
                    Id = habitId,
                    NodeType = NodeType.Habit,
                    HabitType = HabitType.Action,
                    Name = "h_no_config",
                });
                await db.SaveChangesAsync();
            }

            // Seed 3 completions on consecutive days: Apr 1, 2, 3.
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXX");

            // Set clock to Apr 3 (today = last completion day).
            ((FakeClock)fx.Clock).Set(new DateTimeOffset(new DateOnly(2026, 4, 3).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero));

            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new Recordum.Data.Tests.Fixtures.RecordingEventBus());
            var aggr = BuildAggregator(fx, configs);

            // toDate matches "today" (Apr 3) — otherwise Apr 4 reads as a missed scheduled day
            // (StreakRecovery.None absorbs nothing) and closes the run via the Missed branch,
            // which hardcodes IsCurrent=false, instead of exercising the still-open/current branch.
            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 3));
            var r = Assert.Single(runs);
            Assert.Equal(3, r.Length);
            Assert.Equal(new DateOnly(2026, 4, 1), r.Start);
            Assert.Equal(new DateOnly(2026, 4, 3), r.End);
            Assert.True(r.IsCurrent);
            Assert.Null(r.BreakReason);
        }
        finally { await fx.DisposeAsync(); }
    }

    // ---- Frequenza «Libera» (TEL5-1, piano 2026-12-11-sessioni-con-durata, Task 1) ----

    [Theory]
    [InlineData(StreakMode.Daily)]
    [InlineData(StreakMode.Occurrences)]
    [InlineData(StreakMode.Weekly)]
    public async Task Free_habit_with_completions_has_no_streak_in_any_mode(StreakMode mode)
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Free, mode, StreakRecovery.None, new DateOnly(2026, 4, 6) /* lunedì */);
        try
        {
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 6), "X..X.X.XXXX...");

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 6), new DateOnly(2026, 4, 19));
            runs.Should().BeEmpty("una Libera è solo storico: niente serie, nemmeno nei modi che ignorano la frequenza");
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Days_while_free_are_neutral_when_schedule_returns_to_daily()
    {
        var (fx, aggr, habitId) = await SeedAsync(
            ScheduleType.Daily, StreakMode.Daily, StreakRecovery.None, new DateOnly(2026, 4, 1));
        try
        {
            var clock = (FakeClock)fx.Clock;
            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());
            // 1–3 aprile fatti; dal 4 al 7 Libera senza registrazioni; dall'8 di nuovo Daily e fatto.
            await SeedCompletionsAsync(fx, habitId, new DateOnly(2026, 4, 1), "XXX....X");
            clock.Set(new DateTimeOffset(2026, 4, 4, 0, 30, 0, TimeSpan.Zero));
            await configs.UpsertAsync(habitId, c => c.ScheduleType = ScheduleType.Free);
            clock.Set(new DateTimeOffset(2026, 4, 8, 0, 30, 0, TimeSpan.Zero));
            await configs.UpsertAsync(habitId, c => c.ScheduleType = ScheduleType.Daily);
            clock.Set(new DateTimeOffset(2026, 4, 8, 20, 0, 0, TimeSpan.Zero));

            var runs = await aggr.GetHistoryAsync(habitId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 8));
            var r = Assert.Single(runs);
            r.Length.Should().Be(4, "i giorni Liberi non rompono e non contano");
            r.Start.Should().Be(new DateOnly(2026, 4, 1));
        }
        finally { await fx.DisposeAsync(); }
    }

    [Fact]
    public async Task Free_schedule_clears_schedule_fields()
    {
        var (fx, _, habitId) = await SeedAsync(
            ScheduleType.WeeklyX, StreakMode.Weekly, StreakRecovery.None, new DateOnly(2026, 4, 6), weeklyTarget: 3);
        try
        {
            var configs = new HabitConfigService(fx.Factory, fx.Clock, NullLogger<HabitConfigService>.Instance, new RecordingEventBus());
            await configs.UpsertAsync(habitId, c => c.ScheduleType = ScheduleType.Free);

            var cfg = await configs.GetAsync(habitId);
            cfg!.ScheduleType.Should().Be(ScheduleType.Free);
            cfg.ScheduleWeeklyTarget.Should().BeNull();
            cfg.ScheduleDaysJson.Should().BeNull();
            cfg.ScheduleEveryXDays.Should().BeNull();
            cfg.ScheduleMonthlyDaysJson.Should().BeNull();
        }
        finally { await fx.DisposeAsync(); }
    }
}
