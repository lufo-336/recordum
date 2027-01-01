using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Recordum.Plugins.Contracts.Events;
using Xunit;

namespace Recordum.Data.Tests.Services;

public sealed class CorrectSessionEdgeTests
{
    private static TimeZoneInfo CreateTestDstZone()
    {
        var spring = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 29);
        var fall = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 25);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2026, 1, 1),
            new DateTime(2026, 12, 31),
            TimeSpan.FromHours(1),
            spring,
            fall);
        return TimeZoneInfo.CreateCustomTimeZone(
            "TestDst",
            TimeSpan.FromHours(1),
            "TestDst",
            "TestDstStd",
            "TestDstSum",
            [rule]);
    }

    [Fact]
    public async Task Negative_duration_is_rejected()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero));
        await using var fx = new DbFixture(clock);
        var completions = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);

        var act = async () => await completions.CorrectSessionAsync(Guid.NewGuid(), durationSeconds: -1, newTime: null);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task CorrectSession_publishes_CompletionUpdated_and_stamps_UpdatedAtMs()
    {
        var t0 = new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero);
        var clock = new FakeClock(t0);
        await using var fx = new DbFixture(clock);
        var bus = new RecordingEventBus();
        var habitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode { Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Gioco" });
            await db.SaveChangesAsync();
        }
        var completions = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, bus, fx.ResetTimes);

        var id = await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = t0.UtcDateTime,
            CompletedAtMs = t0.ToUnixTimeMilliseconds(),
            DurationSeconds = 600,
        });
        bus.Published.Clear();
        clock.Advance(TimeSpan.FromMinutes(15));

        await completions.CorrectSessionAsync(id, durationSeconds: 1800, newTime: null);

        bus.Published.Should().ContainSingle()
            .Which.Should().BeOfType<CompletionUpdatedPayload>()
            .Which.CompletionId.Should().Be(id);

        await using var verifyDb = await fx.Factory.CreateDbContextAsync();
        var saved = await verifyDb.Completions.AsNoTracking().SingleAsync(c => c.Id == id);
        saved.UpdatedAtMs.Should().Be(clock.UtcNowMs);
    }

    [Fact]
    public async Task Dst_fall_back_ambiguous_time_stays_in_record_day_and_skipped_reset_boundary_is_rejected()
    {
        var dstZone = CreateTestDstZone();
        // Giorno di ritorno all'ora solare (2026-10-25): 02:30 è ambigua; resta nel 2026-10-25.
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 25, 10, 0, 0, TimeSpan.Zero), dstZone);
        await using var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        var resetGapHabitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.AddRange(
                new HabitNode { Id = habitId, NodeType = NodeType.Habit, HabitType = HabitType.Counter, Name = "Autunno" },
                new HabitNode
                {
                    Id = resetGapHabitId,
                    NodeType = NodeType.Habit,
                    HabitType = HabitType.Counter,
                    Name = "Primavera",
                    ResetTime = new TimeOnly(2, 30),
                });
            await db.SaveChangesAsync();
        }
        var completions = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);

        var fallId = await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = clock.UtcNow.UtcDateTime,
            CompletedAtMs = clock.UtcNowMs,
        });

        await completions.CorrectSessionAsync(fallId, durationSeconds: null, newTime: new TimeOnly(2, 30));

        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            var updated = await db.Completions.AsNoTracking().SingleAsync(c => c.Id == fallId);
            (await fx.ResetTimes.GetDayBoundaryAsync(habitId)).DayOf(updated.CompletedAtMs).Should().Be(new DateOnly(2026, 10, 25));
        }

        // Giorno prima del salto primaverile (2026-03-28, reset 02:30): le 02:15 del 29 vengono saltate dal cambio d'ora
        // (il 28 finisce alle 02:00 -> 03:00 del 29): l'istante risultante cade nel giorno 29 e va rifiutato.
        var march28 = new DateTimeOffset(2026, 3, 28, 12, 0, 0, TimeSpan.Zero);
        var springId = await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = resetGapHabitId,
            CompletedAt = march28.UtcDateTime,
            CompletedAtMs = march28.ToUnixTimeMilliseconds(),
        });

        var act = async () => await completions.CorrectSessionAsync(springId, durationSeconds: null, newTime: new TimeOnly(2, 15));

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}
