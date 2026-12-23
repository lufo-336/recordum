using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Services;

/// <summary>Onda 5, Review Focus 1: "Annulla" dopo ■ toglie la sessione registrata passando dai trigger dell'unione
/// (lapide) e rimette il timer com'era, pause comprese.</summary>
public class UndoStopSessionRestoresTimerAndTombstoneTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(DbFixture Fx, FakeClock Clock, CompletionService Completions, ActiveTimerService Timers, Guid HabitId)> ArrangeAsync()
    {
        var clock = new FakeClock(T0);
        var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        await using (var seed = await fx.Factory.CreateDbContextAsync())
        {
            seed.HabitNodes.Add(new HabitNode { Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Allenamento" });
            await seed.SaveChangesAsync();
        }
        var completions = new CompletionService(fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);
        var timers = new ActiveTimerService(fx.Factory, fx.Clock, completions, new RecordingEventBus());
        return (fx, clock, completions, timers, habitId);
    }

    [Fact]
    public async Task Undo_after_stop_removes_the_session_with_a_tombstone_and_restores_the_timer_with_its_pauses()
    {
        var (fx, clock, completions, timers, habitId) = await ArrangeAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Session);
        clock.Advance(TimeSpan.FromMinutes(10));
        await timers.PauseAsync(habitId);
        clock.Advance(TimeSpan.FromMinutes(5));
        await timers.ResumeAsync(habitId);
        clock.Advance(TimeSpan.FromMinutes(20));

        var result = await timers.StopWithSnapshotAsync(habitId);

        result.DurationSeconds.Should().Be(30 * 60, "10 + 20 minuti attivi, la pausa di 5 non conta");
        result.Completion.Id.Should().NotBe(Guid.Empty);
        (await timers.GetActiveAsync(habitId)).Should().BeNull();

        await completions.DeleteAsync(result.Completion.Id);
        var restored = await timers.RestoreAsync(result.PreviousTimer);

        restored.StartedAtMs.Should().Be(T0.ToUnixTimeMilliseconds());
        restored.AccumulatedPausedMs.Should().Be(300_000);
        restored.PausedAtMs.Should().BeNull();
        restored.TimerMode.Should().Be(TimerMode.Session);
        var active = await timers.GetActiveAsync(habitId);
        active.Should().NotBeNull();
        active!.StartedAtMs.Should().Be(T0.ToUnixTimeMilliseconds(), "il cronometro riprende dall'inizio di prima, non da zero");

        await using var db = await fx.Factory.CreateDbContextAsync();
        (await db.Completions.CountAsync(c => c.HabitNodeId == habitId)).Should().Be(0);
        var stones = await db.SyncTombstones.AsNoTracking().ToListAsync();
        stones.Should().Contain(s => s.Entity == "completion" && Guid.Parse(s.EntityId) == result.Completion.Id);
    }

    [Fact]
    public async Task A_timer_stopped_while_paused_comes_back_paused()
    {
        var (fx, clock, completions, timers, habitId) = await ArrangeAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Stopwatch);
        clock.Advance(TimeSpan.FromMinutes(7));
        await timers.PauseAsync(habitId);
        var pausedAt = clock.UtcNowMs;
        clock.Advance(TimeSpan.FromMinutes(3));

        var result = await timers.StopWithSnapshotAsync(habitId);
        result.DurationSeconds.Should().Be(7 * 60);
        await completions.DeleteAsync(result.Completion.Id);
        var restored = await timers.RestoreAsync(result.PreviousTimer);

        restored.PausedAtMs.Should().Be(pausedAt);
        restored.TimerMode.Should().Be(TimerMode.Stopwatch);
    }

    [Fact]
    public async Task Restore_refuses_when_another_timer_started_meanwhile()
    {
        var (fx, clock, _, timers, habitId) = await ArrangeAsync();
        await using var _ = fx;
        await timers.StartAsync(habitId, TimerMode.Session);
        clock.Advance(TimeSpan.FromMinutes(1));
        var result = await timers.StopWithSnapshotAsync(habitId);
        await timers.StartAsync(habitId, TimerMode.Session);

        var restore = async () => await timers.RestoreAsync(result.PreviousTimer);

        await restore.Should().ThrowAsync<TimerAlreadyActiveException>();
    }
}
