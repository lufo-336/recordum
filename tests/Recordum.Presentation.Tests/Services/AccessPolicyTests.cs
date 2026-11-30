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
    // Correzioni del Task 11 (decisione dell'autore, 2026-11-30): abbassare la protezione chiede conferma.
    // Ordine dal più chiuso: Passphrase ogni volta > Impronta > Blocco schermo (impronta o PIN) > Senza chiedere.
    [Theory]
    [InlineData(DeviceUnlockMode.PassphraseEachTime, DeviceUnlockMode.Biometric, true)]
    [InlineData(DeviceUnlockMode.PassphraseEachTime, DeviceUnlockMode.Remembered, true)]
    [InlineData(DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock, true)]
    [InlineData(DeviceUnlockMode.Biometric, DeviceUnlockMode.Remembered, true)]
    [InlineData(DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered, true)]
    [InlineData(DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Biometric, false)]
    [InlineData(DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime, false)]
    [InlineData(DeviceUnlockMode.Biometric, DeviceUnlockMode.PassphraseEachTime, false)]
    [InlineData(DeviceUnlockMode.ScreenLock, DeviceUnlockMode.ScreenLock, false)]
    public void IsWeakerMode_follows_the_order(DeviceUnlockMode from, DeviceUnlockMode to, bool expected) =>
        AccessPolicy.IsWeakerMode(from, to).Should().Be(expected);

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(5, 30, true)]
    [InlineData(30, -1, true)]          // "solo alla chiusura" è il più lungo
    [InlineData(0, -1, true)]
    [InlineData(5, 5, false)]
    [InlineData(30, 5, false)]
    [InlineData(-1, 30, false)]
    [InlineData(-1, 0, false)]
    public void IsLongerRelock_treats_only_on_close_as_the_longest(int from, int to, bool expected) =>
        AccessPolicy.IsLongerRelock(from, to).Should().Be(expected);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(4, 0)]                  // quattro errori di battitura non costano niente
    [InlineData(5, 30)]
    [InlineData(6, 60)]
    [InlineData(7, 120)]
    [InlineData(9, 480)]
    [InlineData(10, 900)]               // tetto: 15 minuti
    [InlineData(40, 900)]
    public void PassphraseRetryDelay_grows_after_five_failures(int failures, int expectedSeconds) =>
        AccessPolicy.PassphraseRetryDelay(failures).Should().Be(TimeSpan.FromSeconds(expectedSeconds));
}
