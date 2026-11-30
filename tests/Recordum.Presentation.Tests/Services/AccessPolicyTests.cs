using FluentAssertions;
using Recordum.Presentation.Services;
using Xunit;

namespace Recordum.Presentation.Tests.Services;

/// <summary>Piano onda 4, Task 11: quando il velo torna a coprire l'app e quando tocca il ripasso della passphrase.</summary>
public class AccessPolicyTests
{
    private static readonly DateTimeOffset Paused = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0, true)]            // subito: anche un ritorno immediato
    [InlineData(0, 3600, true)]
    [InlineData(-1, 0, false)]          // solo alla chiusura: mai mentre il processo vive
    [InlineData(-1, 86_400 * 7, false)]
    [InlineData(5, 299, false)]         // 4:59
    [InlineData(5, 300, true)]          // 5:00
    [InlineData(1, 59, false)]
    [InlineData(1, 60, true)]
    [InlineData(30, 1799, false)]
    [InlineData(30, 1800, true)]
    public void ShouldRelock_follows_the_table(int timeoutMinutes, int secondsAway, bool expected) =>
        AccessPolicy.ShouldRelock(Paused, Paused.AddSeconds(secondsAway), timeoutMinutes).Should().Be(expected);

    [Fact]
    public void ShouldRelock_when_the_clock_went_backwards_locks()
    {
        // Un orologio spostato indietro non deve aprire una finestra senza blocco.
        AccessPolicy.ShouldRelock(Paused, Paused.AddMinutes(-10), 5).Should().BeTrue();
    }

    [Theory]
    [InlineData(0, 400, false)]     // spento
    [InlineData(14, 13, false)]
    [InlineData(14, 14, true)]
    [InlineData(7, 6, false)]
    [InlineData(7, 8, true)]
    [InlineData(30, 30, true)]
    public void IsReminderDue_follows_the_period(int periodDays, int daysSince, bool expected) =>
        AccessPolicy.IsReminderDue(Paused, Paused.AddDays(daysSince), periodDays).Should().Be(expected);

    [Fact]
    public void IsReminderDue_never_checked_is_not_due()
    {
        // L'accensione scrive lastCheck: null vuol dire "acceso e mai contato", non "in ritardo da sempre".
        AccessPolicy.IsReminderDue(null, Paused, 14).Should().BeFalse();
    }
}
