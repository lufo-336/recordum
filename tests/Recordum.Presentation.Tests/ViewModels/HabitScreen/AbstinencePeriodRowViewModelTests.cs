using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Presentation.Formatting;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.HabitScreen;
using Xunit;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.ViewModels.HabitScreen;

[Collection(ProcessGlobalCultureCollection.Name)]
public class AbstinencePeriodRowViewModelTests
{
    /// <summary>«18/09/2026 → 16/10/2026» accanto a «Ricaduta il 16 ott»: la stessa data in due modi.</summary>
    [Theory]
    [InlineData("it-IT", "18 set – 16 ott 2026", "dal 17 ott 2026", "Ricaduta il 16 ott")]
    [InlineData("en-US", "Sep 18 – Oct 16, 2026", "since Oct 17, 2026", "Relapsed on Oct 16")]
    public void A_period_says_its_days_like_the_rest_of_the_app(string culture, string closed, string open, string relapse)
    {
        using var _ = new CultureScope(culture);
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero));
        AbstinencePeriodRowViewModel Row(AbstinencePeriod p) => new(p, new FakeAbstinenceService(), new FakeConfirmationDialog(), clock, DayBoundary.Utc);

        var done = Row(Closed(new DateTime(2026, 9, 18, 8, 0, 0, DateTimeKind.Utc), new DateTime(2026, 10, 16, 21, 0, 0, DateTimeKind.Utc)));
        (done.SinceDisplay, done.RelapsedOnDisplay).Should().Be((closed, relapse));
        var now = Closed(new DateTime(2026, 10, 17, 8, 0, 0, DateTimeKind.Utc), default);
        now.EndedAtMs = null;
        using var running = Row(now);
        running.SinceDisplay.Should().Be(open);
    }

    private static AbstinencePeriod Closed(DateTime start, DateTime end) => new()
    {
        Id = Guid.NewGuid(), HabitNodeId = Guid.NewGuid(),
        StartedAtMs = new DateTimeOffset(start, TimeSpan.Zero).ToUnixTimeMilliseconds(),
        EndedAtMs = new DateTimeOffset(end, TimeSpan.Zero).ToUnixTimeMilliseconds(),
    };

    [Fact]
    public void Closed_period_shows_elapsed_interval_and_relapse()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 31, 12, 0, 0, TimeSpan.Zero));
        var p = Closed(new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 5, 12, 0, 0, 0, DateTimeKind.Utc));
        var sut = new AbstinencePeriodRowViewModel(p, new FakeAbstinenceService(), new FakeConfirmationDialog(), clock, DayBoundary.Utc);

        sut.IsCurrent.Should().BeFalse();
        sut.DurationDisplay.Should().Be(DurationFormat.FormatStopwatch(TimeSpan.FromDays(2))); // 05-10 00:00 → 05-12 00:00 = exactly 2 days elapsed (interval, not a day count)
        sut.RelapsedOnDisplay.Should().NotBeEmpty();
        sut.SinceDisplay.Should().NotBeEmpty();
    }

    [Fact]
    public void Closed_same_day_period_shows_hms_interval_not_a_day_count()
    {
        // A period started and relapsed the same day must read the actual elapsed time,
        // not "1 clean day" (the old calendar-day count bug).
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 10, 20, 0, 0, TimeSpan.Zero));
        var p = Closed(new DateTime(2026, 5, 10, 9, 0, 0, DateTimeKind.Utc), new DateTime(2026, 5, 10, 12, 20, 0, DateTimeKind.Utc));
        var sut = new AbstinencePeriodRowViewModel(p, new FakeAbstinenceService(), new FakeConfirmationDialog(), clock, DayBoundary.Utc);

        sut.DurationDisplay.Should().Be("3:20:00"); // 3h 20m
    }

    [Fact]
    public void Open_period_is_current_and_clock_runs()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 21, 12, 0, 0, TimeSpan.Zero));
        var p = new AbstinencePeriod
        {
            Id = Guid.NewGuid(), HabitNodeId = Guid.NewGuid(),
            StartedAtMs = new DateTimeOffset(new DateTime(2026, 5, 20, 6, 0, 0, DateTimeKind.Utc), TimeSpan.Zero).ToUnixTimeMilliseconds(),
            EndedAtMs = null,
        };
        var sut = new AbstinencePeriodRowViewModel(p, new FakeAbstinenceService(), new FakeConfirmationDialog(), clock, DayBoundary.Utc);

        sut.IsCurrent.Should().BeTrue();
        sut.Clock.Display.Should().Be(DurationFormat.FormatStopwatch(new TimeSpan(1, 6, 0, 0)));
    }

    [Fact]
    public async Task Delete_confirmed_calls_service_and_onDeleted_and_raises_changed()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 31, 12, 0, 0, TimeSpan.Zero));
        var p = Closed(new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 5, 12, 0, 0, 0, DateTimeKind.Utc));
        var abstinence = new FakeAbstinenceService();
        abstinence.Periods[p.HabitNodeId] = new List<AbstinencePeriod> { p };
        var confirm = new FakeConfirmationDialog { Result = true };
        var removed = false; var changed = false;
        var sut = new AbstinencePeriodRowViewModel(p, abstinence, confirm, clock, DayBoundary.Utc, _ => removed = true);
        sut.Changed += (_, _) => changed = true;

        await sut.DeleteCommand.ExecuteAsync(null);

        confirm.Calls.Should().Be(1);
        abstinence.Periods[p.HabitNodeId].Should().BeEmpty();
        removed.Should().BeTrue();
        changed.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_cancelled_does_nothing()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 5, 31, 12, 0, 0, TimeSpan.Zero));
        var p = Closed(new DateTime(2026, 5, 10, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 5, 12, 0, 0, 0, DateTimeKind.Utc));
        var abstinence = new FakeAbstinenceService();
        abstinence.Periods[p.HabitNodeId] = new List<AbstinencePeriod> { p };
        var sut = new AbstinencePeriodRowViewModel(p, abstinence, new FakeConfirmationDialog { Result = false }, clock, DayBoundary.Utc, _ => { });

        await sut.DeleteCommand.ExecuteAsync(null);

        abstinence.Periods[p.HabitNodeId].Should().ContainSingle();
    }
}
