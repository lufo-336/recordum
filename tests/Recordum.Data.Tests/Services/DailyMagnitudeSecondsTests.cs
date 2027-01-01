using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Data.Tests.Fixtures;
using Xunit;

namespace Recordum.Data.Tests.Services;

public sealed class DailyMagnitudeSecondsTests
{
    private static readonly TimeZoneInfo Plus2 =
        TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");

    [Fact]
    public async Task Daily_magnitude_carries_seconds()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 8, 18, 8, 0, 0, TimeSpan.Zero), Plus2);
        await using var fx = new DbFixture(clock);
        var habitId = Guid.NewGuid();
        await using (var db = await fx.Factory.CreateDbContextAsync())
        {
            db.HabitNodes.Add(new HabitNode
            {
                Id = habitId,
                NodeType = NodeType.Habit,
                HabitType = HabitType.Counter,
                Name = "Alan Wake 2",
                ResetTime = new TimeOnly(4, 0),
            });
            await db.SaveChangesAsync();
        }
        var completions = new CompletionService(
            fx.Factory, fx.Clock, NullLogger<CompletionService>.Instance, new RecordingEventBus(), fx.ResetTimes);

        // Giorno 18 (reset 04:00): due sessioni cronometrate (20 min + 10 min) e un +1 senza durata;
        // la terza sessione è alle 01:30 locali del 19 (= 23:30Z del 18), quindi appartiene ancora al giorno 18.
        await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = new DateTime(2026, 8, 18, 10, 0, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 8, 18, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            DurationSeconds = 1200,
        });
        await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = new DateTime(2026, 8, 18, 14, 0, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 8, 18, 14, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            DurationSeconds = null,
        });
        await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = new DateTime(2026, 8, 18, 23, 30, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 8, 18, 23, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            DurationSeconds = 600,
        });

        // Giorno 19: solo +1 senza durata -> Seconds = 0, Magnitude = 2.
        await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = new DateTime(2026, 8, 19, 10, 0, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 8, 19, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            DurationSeconds = null,
        });
        await completions.RecordAsync(new Old.Completion
        {
            HabitNodeId = habitId,
            CompletedAt = new DateTime(2026, 8, 19, 11, 0, 0, DateTimeKind.Utc),
            CompletedAtMs = new DateTimeOffset(2026, 8, 19, 11, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            DurationSeconds = null,
        });

        var mags = await completions.GetDailyMagnitudeAsync(habitId, 2026, 8);

        var day18 = mags.Single(m => m.Date == new DateOnly(2026, 8, 18));
        day18.Magnitude.Should().Be(3m);
        day18.Seconds.Should().Be(1800L);

        var day19 = mags.Single(m => m.Date == new DateOnly(2026, 8, 19));
        day19.Magnitude.Should().Be(2m);
        day19.Seconds.Should().Be(0L);
    }
}
