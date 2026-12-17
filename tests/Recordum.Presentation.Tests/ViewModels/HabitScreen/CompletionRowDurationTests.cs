using System.Globalization;
using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Core.Time;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

/// <summary>TEL5-20: la Cronologia di un contatore a sessioni elencava solo gli orari, senza durate.</summary>
public class CompletionRowDurationTests
{
    private static readonly DateTimeOffset End = new(2026, 12, 14, 12, 43, 0, TimeSpan.Zero);

    private static CompletionRowViewModel Row(int? durationSeconds, bool interval) => new(
        new Completion
        {
            Id = Guid.NewGuid(),
            HabitNodeId = Guid.NewGuid(),
            CompletedAt = End.UtcDateTime,
            CompletedAtMs = End.ToUnixTimeMilliseconds(),
            DurationSeconds = durationSeconds,
            StartedAt = interval ? End.AddMinutes(-30).UtcDateTime : null,
            StartedAtMs = interval ? End.AddMinutes(-30).ToUnixTimeMilliseconds() : null,
            EndedAt = interval ? End.UtcDateTime : null,
            EndedAtMs = interval ? End.ToUnixTimeMilliseconds() : null,
        },
        new FakeCompletionService(),
        dayBoundary: DayBoundary.Utc);

    private static string T(int h, int m) => new DateTime(2026, 12, 14, h, m, 0).ToString("t", CultureInfo.CurrentCulture);

    [Fact]
    public void A_session_with_a_duration_says_it_in_words()
    {
        var row = Row(1800, interval: false);

        row.HasDuration.Should().BeTrue();
        row.DurationLabel.Should().Be("30 min");
        row.TimeLabel.Should().Be(T(12, 43));
    }

    [Fact]
    public void A_session_with_start_and_end_shows_the_range()
    {
        var row = Row(1800, interval: true);

        row.TimeLabel.Should().Be($"{T(12, 13)}–{T(12, 43)}");
        row.DurationLabel.Should().Be("30 min");
    }

    [Fact]
    public void A_record_without_duration_shows_only_its_time()
    {
        var row = Row(null, interval: false);

        row.HasDuration.Should().BeFalse();
        row.DurationLabel.Should().BeNull();
        row.TimeLabel.Should().Be(T(12, 43));
    }
}
