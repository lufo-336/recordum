using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Startup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Startup;

/// <summary>"Blocca di nuovo" (spec §8.4): un velo sopra la cornice, il database resta aperto. Pausa e ripresa le
/// manda l'activity; il riquadro dell'impronta o del PIN mette in pausa l'activity a sua volta, e non deve
/// richiudere il velo che sta aprendo.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class AppLockViewModelTests : IDisposable
{
    private const string Right = "correct horse battery staple";
    private static readonly DateTimeOffset Start = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
    private readonly CultureInfo? _previous = Strings.Culture;

    public AppLockViewModelTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previous;

    private sealed record Sut(AppLockViewModel Vm, FakeDeviceKeyAccess Keys, FakePassphraseCheck Check, FakeClock Clock);

    private static async Task<Sut> CreateAsync(DeviceUnlockMode mode, int relockMinutes = 5, bool arm = true)
    {
        var settings = new FakeAppSettingService
        {
            Store = { [SecurityPreferences.RelockKey] = relockMinutes.ToString(CultureInfo.InvariantCulture) },
        };
        var clock = new FakeClock(Start);
        var prefs = new SecurityPreferences(settings, clock);
        await prefs.InitializeAsync();
        var keys = new FakeDeviceKeyAccess(
            DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime)
        { Mode = mode };
        var check = new FakePassphraseCheck(Right);
        var vm = new AppLockViewModel(keys, check, prefs, clock);
        if (arm) vm.Arm();
        return new Sut(vm, keys, check, clock);
    }

    private static async Task AwayAsync(Sut s, TimeSpan away)
    {
        s.Vm.OnPaused();
        s.Clock.Advance(away);
        await s.Vm.OnResumedAsync();
    }

    [Fact]
    public async Task Starts_unlocked()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric);

        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Back_before_the_timeout_stays_open()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 5);

        await AwayAsync(s, TimeSpan.FromSeconds(299));

        s.Vm.IsLocked.Should().BeFalse();
        s.Keys.ConfirmCalls.Should().Be(0);
    }

    [Fact]
    public async Task Back_after_the_timeout_locks_and_asks_the_fingerprint_at_once()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 1);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();

        var resumed = AwayAsync(s, TimeSpan.FromMinutes(1));

        s.Vm.IsLocked.Should().BeTrue();
        s.Vm.CanUseDevice.Should().BeTrue();
        s.Keys.ConfirmCalls.Should().Be(1, "col modo impronta il riquadro si apre da solo");

        s.Keys.PendingConfirm.SetResult(true);
        await resumed;
        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Pauses_while_the_prompt_is_open_do_not_lock_again()
    {
        // Il PIN del blocco schermo apre un'activity di sistema: pausa e ripresa arrivano mentre si conferma. Con
        // "Subito" il velo si riaprirebbe all'infinito.
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
        var resumed = AwayAsync(s, TimeSpan.FromSeconds(10));
        s.Vm.IsLocked.Should().BeTrue();

        s.Vm.OnPaused();                       // il riquadro di sistema copre l'activity
        s.Clock.Advance(TimeSpan.FromSeconds(5));
        s.Keys.PendingConfirm.SetResult(true); // PIN giusto
        await resumed;
        await s.Vm.OnResumedAsync();           // l'activity torna in primo piano

        s.Vm.IsLocked.Should().BeFalse();
        s.Keys.ConfirmCalls.Should().Be(1);
    }

    [Fact]
    public async Task Immediately_locks_on_any_return()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 0);

        await AwayAsync(s, TimeSpan.Zero);

        s.Vm.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task Only_on_close_never_locks_while_alive()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: -1);

        await AwayAsync(s, TimeSpan.FromDays(3));

        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Without_asking_never_locks()
    {
        // Con "Senza chiedere" la riga "Blocca di nuovo" non c'è: un valore rimasto da prima non deve valere.
        var s = await CreateAsync(DeviceUnlockMode.Remembered, relockMinutes: 0);

        await AwayAsync(s, TimeSpan.FromHours(1));

        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Not_armed_ignores_pause_and_resume()
    {
        // Il riquadro dello sblocco d'avvio mette in pausa l'activity prima che ci sia una Home da coprire.
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0, arm: false);

        await AwayAsync(s, TimeSpan.FromMinutes(10));
        s.Vm.Arm();
        await s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task With_passphrase_every_time_no_prompt_and_the_passphrase_unlocks()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 1);
        var unlocked = 0;
        s.Vm.Unlocked += (_, _) => unlocked++;
        await AwayAsync(s, TimeSpan.FromMinutes(2));

        s.Vm.IsLocked.Should().BeTrue();
        s.Vm.CanUseDevice.Should().BeFalse();
        s.Keys.ConfirmCalls.Should().Be(0);

        s.Vm.Passphrase = "wrong wrong wrong";
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeTrue();
        s.Vm.ErrorMessage.Should().Be("Wrong passphrase. Try again.");
        s.Vm.Passphrase.Should().BeEmpty();

        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse();
        s.Vm.ErrorMessage.Should().BeNull();
        s.Vm.Passphrase.Should().BeEmpty();
        unlocked.Should().Be(1);
    }

    [Fact]
    public async Task A_cancelled_fingerprint_leaves_the_veil_with_retry_and_the_passphrase()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 1);
        s.Keys.ConfirmAnswers.Enqueue(false);
        await AwayAsync(s, TimeSpan.FromMinutes(2));

        s.Vm.IsLocked.Should().BeTrue("annullato il riquadro, si resta dietro il velo");

        s.Keys.ConfirmAnswers.Enqueue(true);
        await s.Vm.UnlockWithDeviceCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse();
        s.Keys.ConfirmCalls.Should().Be(2);
    }

    [Fact]
    public async Task The_passphrase_also_opens_the_veil_in_fingerprint_mode()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 1);
        await AwayAsync(s, TimeSpan.FromMinutes(2));

        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);

        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Leaving_again_while_locked_keeps_it_locked_and_does_not_stack_prompts()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 1);
        await AwayAsync(s, TimeSpan.FromMinutes(2));

        await AwayAsync(s, TimeSpan.FromMinutes(10));

        s.Vm.IsLocked.Should().BeTrue();
        s.Keys.ConfirmCalls.Should().Be(0);
    }
}
