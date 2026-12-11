using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services.Queries;
using Recordum.Data.Tests.Fixtures;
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
        var chapterMetricId = Guid.NewGuid();
        var timerStartMs = new DateTimeOffset(2026, 8, 18, 22, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var pausedAtMs = new DateTimeOffset(2026, 8, 18, 23, 10, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.AddRange(
                new HabitNode
                {
                    Id = sessionHabitId,
                    NodeType = NodeType.Habit,
                    HabitType = HabitType.Counter,
                    Name = "Lettura",
                    ResetTime = new TimeOnly(4, 0),
                },
                new HabitNode
                {
                    Id = secondSessionHabitId,
                    NodeType = NodeType.Habit,
                    HabitType = HabitType.Counter,
                    Name = "Meditazione",
                });
            db.HabitConfigs.AddRange(
                new HabitConfig
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = sessionHabitId,
                    HasIntegratedTimer = true,
                    TimerMode = TimerMode.Stopwatch,
                },
                new HabitConfig
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = secondSessionHabitId,
                    HasIntegratedTimer = true,
                    TimerMode = TimerMode.Countdown,
                    TimerTargetSeconds = 600,
                });
            db.MetricDefinitions.Add(new MetricDefinition
            {
                Id = chapterMetricId,
                HabitNodeId = sessionHabitId,
                Name = "Capitolo",
                Type = MetricType.Integer,
                SortOrder = 0,
            });

            // Due sessioni di oggi (18/08 secondo reset 04:00): una cronometrata (1800s) e un +1 senza durata.
            var c1Id = Guid.NewGuid();
            db.Completions.AddRange(
                new Completion
                {
                    Id = c1Id,
                    HabitNodeId = sessionHabitId,
                    CompletedAt = new DateTime(2026, 8, 18, 12, 0, 0, DateTimeKind.Utc),
                    CompletedAtMs = new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                    DurationSeconds = 1800,
                },
                new Completion
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = sessionHabitId,
                    CompletedAt = new DateTime(2026, 8, 18, 23, 0, 0, DateTimeKind.Utc),
                    CompletedAtMs = new DateTimeOffset(2026, 8, 18, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                    DurationSeconds = null,
                },
                // Ieri (prima delle 04:00 locali del 18): non entra nei totali di oggi.
                new Completion
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = sessionHabitId,
                    CompletedAt = new DateTime(2026, 8, 18, 1, 0, 0, DateTimeKind.Utc),
                    CompletedAtMs = new DateTimeOffset(2026, 8, 18, 1, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
                    DurationSeconds = 9999,
                });
            db.CompletionValues.Add(new CompletionValue
            {
                Id = Guid.NewGuid(),
                CompletionId = c1Id,
                MetricDefinitionId = chapterMetricId,
                SeriesIndex = 0,
                ValueInteger = 5,
            });

            db.ActiveTimers.Add(new ActiveTimer
            {
                Id = Guid.NewGuid(),
                HabitNodeId = sessionHabitId,
                StartedAtMs = timerStartMs,
                TimerMode = TimerMode.Stopwatch,
                AccumulatedPausedMs = 120_000,
                PausedAtMs = pausedAtMs,
            });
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
        row.SessionTimerStartedAtMs.Should().Be(timerStartMs);
        row.SessionTimerAccumulatedPausedMs.Should().Be(120_000L);
        row.SessionTimerPausedAtMs.Should().Be(pausedAtMs);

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
            db.HabitNodes.AddRange(
                new HabitNode { Id = workoutId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Workout log" },
                new HabitNode { Id = oldTimeHabitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Vecchio tempo" });
            db.HabitConfigs.AddRange(
                new HabitConfig
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = workoutId,
                    HasIntegratedTimer = true,
                    TimerMode = TimerMode.Session,
                    SessionBaseTimer = true,
                },
                new HabitConfig
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = oldTimeHabitId,
                    HasIntegratedTimer = true,
                    TimerMode = TimerMode.Stopwatch,
                });
            db.MetricDefinitions.AddRange(
                new MetricDefinition
                {
                    // Workout log ha i suoi campi (serie, carico): è questo che lo tiene fuori dalle sessioni.
                    Id = Guid.NewGuid(),
                    HabitNodeId = workoutId,
                    Name = "Ripetizioni",
                    Type = MetricType.Integer,
                    SortOrder = 0,
                },
                new MetricDefinition
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = oldTimeHabitId,
                    Name = "Pagine",
                    Type = MetricType.Integer,
                    SortOrder = 0,
                },
                new MetricDefinition
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = oldTimeHabitId,
                    Name = "Tempo",
                    Type = MetricType.Seconds,
                    SortOrder = 1,
                });
            db.Completions.AddRange(
                new Completion
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = workoutId,
                    CompletedAt = clock.UtcNow.UtcDateTime,
                    CompletedAtMs = clock.UtcNowMs,
                    DurationSeconds = 1200,
                },
                new Completion
                {
                    Id = Guid.NewGuid(),
                    HabitNodeId = oldTimeHabitId,
                    CompletedAt = clock.UtcNow.UtcDateTime,
                    CompletedAtMs = clock.UtcNowMs,
                    DurationSeconds = 900,
                });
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
