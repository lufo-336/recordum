using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Services;

/// <summary>TEL5-1 (piano 2026-12-11-sessioni-con-durata, Task 3): correggere durata e ora di una sessione già
/// registrata. La durata è sempre netta (pause escluse); «ora» è l'ora locale dentro il giorno della registrazione.</summary>
public sealed class CorrectSessionTests
{
    private static readonly TimeZoneInfo Plus2 =
        TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    // 10:00 locali (+2) del 2026-08-18.
    private static readonly DateTimeOffset TenLocal = new(2026, 8, 18, 8, 0, 0, TimeSpan.Zero);

    private static async Task<(DbFixture Fx, FakeClock Clock, CompletionService Completions, ActiveTimerService Timers, Guid HabitId)> SeedAsync(
        TimeOnly? resetTime = null)
    {
        var clock = new FakeClock(TenLocal, Plus2);
        var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode
            {
                Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Alan Wake 2",
                ResetTime = resetTime,
            });
            await db.SaveChangesAsync();
        }
        var completions = new CompletionService(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        var timers = new ActiveTimerService(fx.Factory, fx.Clock, completions, new RecordingEventBus());
        return (fx, clock, completions, timers, habitId);
    }

    private static async Task<Completion> ReloadAsync(DbFixture fx, Guid id)
    {
        await using var db = await fx.Factory.CreateDbContextAsync();
        return await db.Completions.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    [Fact]
    public async Task Changing_duration_of_timed_session_moves_end_not_start()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromHours(2));
        var stopped = await timers.StopAsync(habitId);
        var startMs = stopped.StartedAtMs!.Value;

        await completions.CorrectSessionAsync(stopped.Id, durationSeconds: 90 * 60, newTime: null);

        var c = await ReloadAsync(fx, stopped.Id);
        c.DurationSeconds.Should().Be(5400);
        c.StartedAtMs.Should().Be(startMs, "correggere la durata non sposta l'inizio");
        c.EndedAtMs.Should().Be(startMs + 5400_000);
        c.CompletedAtMs.Should().Be(c.EndedAtMs, "una sessione cronometrata è registrata alla sua fine");
        c.EndedAt.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(startMs + 5400_000).UtcDateTime);
        c.CompletedAt.Should().Be(c.EndedAt!.Value);
    }

    [Fact]
    public async Task Changing_time_of_timed_session_shifts_whole_interval()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromHours(2));
        var stopped = await timers.StopAsync(habitId);

        // Ora = inizio della sessione: dalle 10:00 alle 14:00 locali.
        await completions.CorrectSessionAsync(stopped.Id, durationSeconds: null, newTime: new TimeOnly(14, 0));

        var c = await ReloadAsync(fx, stopped.Id);
        var start14 = new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        c.StartedAtMs.Should().Be(start14);
        c.EndedAtMs.Should().Be(start14 + 7200_000);
        c.CompletedAtMs.Should().Be(c.EndedAtMs);
        c.DurationSeconds.Should().Be(7200);
    }

    [Fact]
    public async Task Pause_accumulated_session_keeps_net_duration_and_wall_interval_when_shifted()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromMinutes(30));
        await timers.PauseAsync(habitId);
        clock.Advance(TimeSpan.FromMinutes(30));
        await timers.ResumeAsync(habitId);
        clock.Advance(TimeSpan.FromMinutes(60));
        var stopped = await timers.StopAsync(habitId);
        stopped.DurationSeconds.Should().Be(5400, "premessa: la durata del cronometro è netta");

        await completions.CorrectSessionAsync(stopped.Id, durationSeconds: null, newTime: new TimeOnly(15, 0));

        var c = await ReloadAsync(fx, stopped.Id);
        c.DurationSeconds.Should().Be(5400);
        (c.EndedAtMs - c.StartedAtMs).Should().Be(7200_000, "spostare l'ora trasla l'intervallo intero, pause comprese");
    }

    [Fact]
    public async Task Manual_session_gets_duration_and_late_time_stays_in_its_reset_day()
    {
        // Reset alle 04:00: il giorno del 18 va dalle 04:00 del 18 alle 04:00 del 19 (ore locali +2).
        var (fx, clock, completions, _, habitId) = await SeedAsync(resetTime: new TimeOnly(4, 0));
        await using var _fx = fx;
        clock.Set(new DateTimeOffset(2026, 8, 18, 20, 10, 0, TimeSpan.Zero)); // 22:10 locali del 18
        var id = await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = clock.UtcNow.UtcDateTime,
            CompletedAtMs = clock.UtcNowMs,
        });

        await completions.CorrectSessionAsync(id, durationSeconds: 40 * 60, newTime: new TimeOnly(1, 30));

        var c = await ReloadAsync(fx, id);
        c.DurationSeconds.Should().Be(2400);
        c.StartedAtMs.Should().BeNull("una sessione a mano non ha un intervallo");
        // 01:30 dentro il giorno del 18 con reset 04:00 = 01:30 locali del 19 = 23:30Z del 18.
        c.CompletedAtMs.Should().Be(new DateTimeOffset(2026, 8, 18, 23, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());
        (await fx.ResetTimes.GetDayBoundaryAsync(habitId)).DayOf(c.CompletedAtMs).Should().Be(new DateOnly(2026, 8, 18));
    }

    // Copre punto 1 della review: correggere la durata oltre il reset è rifiutato senza salvare nulla.
    [Fact]
    public async Task Duration_crossing_reset_boundary_is_rejected_without_saving()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        // 23:30 locali (+2) del 18/08 -> 23:45 locali (+2) del 18/08 (giorno = 18/08 con reset 00:00).
        clock.Set(new DateTimeOffset(2026, 8, 18, 21, 30, 0, TimeSpan.Zero));
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromMinutes(15));
        var stopped = await timers.StopAsync(habitId);

        var act = async () => await completions.CorrectSessionAsync(stopped.Id, durationSeconds: 45 * 60, newTime: null);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        var c = await ReloadAsync(fx, stopped.Id);
        c.DurationSeconds.Should().Be(900);
        c.EndedAtMs.Should().Be(stopped.EndedAtMs);
        c.CompletedAtMs.Should().Be(stopped.CompletedAtMs);
    }

    // Copre punto 1 della review: timer 23:30->00:15 corretto alle 23:40 resta sul suo giorno con inizio 23:40 del giorno di prima.
    [Fact]
    public async Task Timed_session_crossing_midnight_corrected_near_start_stays_on_its_record_day()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        // 23:30 locali (+2) del 18/08 -> 00:15 locali (+2) del 19/08 (CompletedAt nel giorno 19/08 con reset 00:00).
        clock.Set(new DateTimeOffset(2026, 8, 18, 21, 30, 0, TimeSpan.Zero));
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromMinutes(45));
        var stopped = await timers.StopAsync(habitId);

        await completions.CorrectSessionAsync(stopped.Id, durationSeconds: null, newTime: new TimeOnly(23, 40));

        var c = await ReloadAsync(fx, stopped.Id);
        var expectedStart = new DateTimeOffset(2026, 8, 18, 21, 40, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var expectedEnd = new DateTimeOffset(2026, 8, 18, 22, 25, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        c.StartedAtMs.Should().Be(expectedStart, "23:40 più vicino a 23:30 resta il 18/08");
        c.EndedAtMs.Should().Be(expectedEnd);
        c.CompletedAtMs.Should().Be(expectedEnd);
        (await fx.ResetTimes.GetDayBoundaryAsync(habitId)).DayOf(c.CompletedAtMs).Should().Be(new DateOnly(2026, 8, 19));
    }

    // Copre punto 1 della review: spostare una sessione cronometrata fuori dal suo giorno di registrazione è rifiutato senza salvare.
    [Fact]
    public async Task Shifting_timed_session_out_of_record_day_is_rejected_without_saving()
    {
        var (fx, clock, completions, timers, habitId) = await SeedAsync();
        await using var _ = fx;
        // 23:30 -> 00:15 (19/08). Spostare l'inizio alle 23:00 porterebbe la fine alle 23:45 del 18/08.
        clock.Set(new DateTimeOffset(2026, 8, 18, 21, 30, 0, TimeSpan.Zero));
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromMinutes(45));
        var stopped = await timers.StopAsync(habitId);

        var act = async () => await completions.CorrectSessionAsync(stopped.Id, durationSeconds: null, newTime: new TimeOnly(23, 0));

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        var c = await ReloadAsync(fx, stopped.Id);
        c.StartedAtMs.Should().Be(stopped.StartedAtMs);
        c.CompletedAtMs.Should().Be(stopped.CompletedAtMs);
    }
}
