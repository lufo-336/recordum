using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
using Recordum.TestKit;
using Xunit;

namespace Recordum.Data.Tests.Services;

public sealed class SessionCounterTreeQueryTests
{
    private static readonly TimeZoneInfo Plus2 =
        TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    [Fact]
    public async Task Session_counter_with_extra_field_has_session_timer_and_today_totals()
    {
        // 2026-08-19 01:30 locali (+2) = 2026-08-18 23:30Z. Con reset alle 04:00, "oggi" è ancora il 2026-08-18.
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 18, 23, 30, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);

        var sessionHabitId = Guid.NewGuid();
        var secondSessionHabitId = Guid.NewGuid();
        var chapter = Field.Number("Capitolo");
        var timerStart = new DateTimeOffset(2026, 8, 18, 22, 0, 0, TimeSpan.Zero);
        var pausedAt = new DateTimeOffset(2026, 8, 18, 23, 10, 0, TimeSpan.Zero);

        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            HabitRecipe.Sessions("Lettura", chapter).WithId(sessionHabitId).With(n => n.ResetTime = new TimeOnly(4, 0)).AddTo(db);
            HabitRecipe.Sessions("Meditazione").WithId(secondSessionHabitId)
                .Configure(c => (c.TimerMode, c.TimerTargetSeconds) = (TimerMode.Countdown, 600)).AddTo(db);

            // Due sessioni di oggi (18/08 secondo reset 04:00): una cronometrata (1800s) e un +1 senza durata.
            var timed = db.AddRecord(sessionHabitId, new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero), (chapter.Id, 5));
            db.Completions.Local.Single(c => c.Id == timed).DurationSeconds = 1800;
            db.AddRecord(sessionHabitId, new DateTimeOffset(2026, 8, 18, 23, 0, 0, TimeSpan.Zero));
            // Ieri (prima delle 04:00 locali del 18): non entra nei totali di oggi.
            db.AddDuration(sessionHabitId, new DateTimeOffset(2026, 8, 18, 1, 0, 0, TimeSpan.Zero), 9999);
            db.AddRunningTimer(sessionHabitId, timerStart, pausedAt, TimeSpan.FromMinutes(2));
            await db.SaveChangesAsync();
        }

        var query = new HabitTreeQueryService(fx.Factory, fx.Clock, fx.ResetTimes);
        using var scope = fx.CountCommands();
        var rows = await query.GetHomeTreeAsync();

        // Nessuna query per riga: il conteggio SQL resta costante in blocco.
        scope.Count.Should().BeLessThanOrEqualTo(15);

        var row = rows.Single(r => r.HabitNodeId == sessionHabitId);
        row.HasSessionTimer.Should().BeTrue();
        row.IsSessionTimerRunning.Should().BeTrue();
        row.TodaySessionCount.Should().Be(2);
        row.TodaySessionSeconds.Should().Be(1800L);
        row.SessionTimerStartedAtMs.Should().Be(timerStart.ToUnixTimeMilliseconds());
        row.SessionTimerAccumulatedPausedMs.Should().Be(120_000L);
        row.SessionTimerPausedAtMs.Should().Be(pausedAt.ToUnixTimeMilliseconds());

        var secondRow = rows.Single(r => r.HabitNodeId == secondSessionHabitId);
        secondRow.HasSessionTimer.Should().BeTrue();
        secondRow.IsSessionTimerRunning.Should().BeFalse();
        secondRow.TodaySessionCount.Should().Be(0);
        secondRow.TodaySessionSeconds.Should().Be(0L);
        secondRow.SessionTimerStartedAtMs.Should().BeNull();
    }

    [Fact]
    public async Task Workout_log_and_old_time_field_counters_are_not_session_counters()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero));
        await using var fx = new DbFixture(clock);

        var workoutId = Guid.NewGuid();
        var oldTimeHabitId = Guid.NewGuid();

        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            // Workout log ha i suoi campi (serie, carico): è questo che lo tiene fuori dalle sessioni.
            HabitRecipe.Measures("Workout log", Field.Number("Ripetizioni")).WithId(workoutId)
                .Configure(c => (c.HasIntegratedTimer, c.TimerMode, c.SessionBaseTimer) = (true, TimerMode.Session, true)).AddTo(db);
            HabitRecipe.Sessions("Vecchio tempo", Field.Number("Pagine"), Field.Duration("Tempo")).WithId(oldTimeHabitId).AddTo(db);
            db.AddDuration(workoutId, clock.UtcNow, 1200);
            db.AddDuration(oldTimeHabitId, clock.UtcNow, 900);
            db.ActiveTimers.Add(new ActiveTimer
            {
                Id = Guid.NewGuid(),
                HabitNodeId = workoutId,
                StartedAtMs = clock.UtcNowMs - 60_000,
                TimerMode = TimerMode.Session,
            });
            await db.SaveChangesAsync();
        }

        var query = new HabitTreeQueryService(fx.Factory, fx.Clock, fx.ResetTimes);
        var rows = await query.GetHomeTreeAsync();

        var workoutRow = rows.Single(r => r.HabitNodeId == workoutId);
        workoutRow.HasSessionTimer.Should().BeFalse();
        workoutRow.IsSessionTimerRunning.Should().BeFalse();
        workoutRow.TodaySessionCount.Should().Be(0);
        workoutRow.TodaySessionSeconds.Should().Be(0L);
        workoutRow.SessionTimerStartedAtMs.Should().BeNull();

        var oldTimeRow = rows.Single(r => r.HabitNodeId == oldTimeHabitId);
        oldTimeRow.HasSessionTimer.Should().BeFalse();
        oldTimeRow.IsSessionTimerRunning.Should().BeFalse();
        oldTimeRow.TodaySessionCount.Should().Be(0);
        oldTimeRow.TodaySessionSeconds.Should().Be(0L);
    }
}
