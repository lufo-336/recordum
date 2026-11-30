using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Settings;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Settings;

/// <summary>Impostazioni › Sicurezza del telefono (schermi 2a e 2b, spec §8.4): un solo ViewModel, le righe secondo
/// quello che il dispositivo sa fare.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class SecuritySettingsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);
    private readonly CultureInfo? _previous = Strings.Culture;

    public SecuritySettingsViewModelTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previous;

    private static readonly DeviceUnlockMode[] AllModes =
        [DeviceUnlockMode.Biometric, DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime];

    private static async Task<(SecuritySettingsViewModel Vm, FakeDeviceKeyAccess Keys, FakeAppSettingService Settings, SecurityPreferences Prefs)> CreateAsync(
        DeviceUnlockMode mode, DeviceUnlockMode[]? supported = null, FakeAppSettingService? settings = null)
    {
        var keys = new FakeDeviceKeyAccess(supported ?? AllModes) { Mode = mode };
        settings ??= new FakeAppSettingService();
        var prefs = new SecurityPreferences(settings, new FakeClock(Now));
        await prefs.InitializeAsync();
        var vm = new SecuritySettingsViewModel(keys, prefs);
        await vm.InitializeAsync();
        return (vm, keys, settings, prefs);
    }

    [Fact]
    public async Task Opening_lists_the_supported_modes_in_order_with_the_current_one_selected()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);

        vm.Opening.Choices.Select(c => c.Title).Should().Equal(
            "With fingerprint", "With screen lock", "Without asking", "Passphrase every time");
        vm.Opening.Choices.Select(c => c.Hint).Should().Equal(
            "Only the fingerprint, not the PIN. Your passphrase stays as the fallback.",
            "Fingerprint or the phone's PIN, as when you unlock it. Your passphrase stays as the fallback.",
            "The phone's screen lock is enough. Your data stays encrypted on disk.",
            "The most locked down. About a second longer to open.");
        vm.Opening.Choices.Where(c => c.IsSelected).Select(c => c.Title).Should().Equal("With screen lock");
        vm.CurrentMode.Should().Be(DeviceUnlockMode.ScreenLock);
    }

    [Fact]
    public async Task Without_a_fingerprint_the_fingerprint_choice_is_not_there()
    {
        // Il telefono dell'autore: solo il PIN, nessuna impronta registrata.
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock,
            [DeviceUnlockMode.ScreenLock, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime]);

        vm.Opening.Choices.Select(c => c.Value).Should().Equal(
            (int)DeviceUnlockMode.ScreenLock, (int)DeviceUnlockMode.Remembered, (int)DeviceUnlockMode.PassphraseEachTime);
    }

    [Fact]
    public async Task Choosing_an_opening_mode_rewrites_the_keychain_and_moves_the_selection()
    {
        var (vm, keys, settings, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);
        var passphrase = vm.Opening.Choices.Single(c => c.Value == (int)DeviceUnlockMode.PassphraseEachTime);

        await vm.Opening.SelectCommand.ExecuteAsync(passphrase);

        keys.SetCalls.Should().Equal(DeviceUnlockMode.PassphraseEachTime);
        vm.CurrentMode.Should().Be(DeviceUnlockMode.PassphraseEachTime);
        vm.Opening.Choices.Where(c => c.IsSelected).Should().ContainSingle().Which.Should().BeSameAs(passphrase);
        settings.SetCount.Should().Be(0, "il modo è lo stato del portachiavi, non un'impostazione nel database (spec §8.1)");
    }

    [Fact]
    public async Task A_failed_mode_change_keeps_the_old_selection_and_says_so()
    {
        var (vm, keys, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);
        keys.ThrowOnSet = new InvalidOperationException("keystore");

        await vm.Opening.SelectCommand.ExecuteAsync(vm.Opening.Choices.Single(c => c.Value == (int)DeviceUnlockMode.Remembered));

        vm.CurrentMode.Should().Be(DeviceUnlockMode.ScreenLock);
        vm.Opening.Choices.Where(c => c.IsSelected).Select(c => c.Value).Should().Equal((int)DeviceUnlockMode.ScreenLock);
        vm.ErrorMessage.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData(DeviceUnlockMode.Biometric, true)]
    [InlineData(DeviceUnlockMode.ScreenLock, true)]
    [InlineData(DeviceUnlockMode.PassphraseEachTime, true)]
    [InlineData(DeviceUnlockMode.Remembered, false)]
    public async Task The_relock_row_disappears_with_Without_asking(DeviceUnlockMode mode, bool shows)
    {
        var (vm, _, _, _) = await CreateAsync(mode);

        vm.ShowsRelock.Should().Be(shows);
    }

    [Fact]
    public async Task The_relock_row_follows_a_mode_change()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await vm.Opening.SelectCommand.ExecuteAsync(vm.Opening.Choices.Single(c => c.Value == (int)DeviceUnlockMode.Remembered));

        vm.ShowsRelock.Should().BeFalse();
        raised.Should().Contain(nameof(SecuritySettingsViewModel.ShowsRelock));
    }

    [Fact]
    public async Task Relock_choices_and_summary()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);

        vm.Relock.Title.Should().Be("Lock again");
        vm.Relock.Intro.Should().Be("When you come back after leaving, it asks again.");
        vm.Relock.Choices.Select(c => c.Value).Should().Equal(0, 1, 5, 30, -1);
        vm.Relock.Choices.Select(c => c.Title).Should().Equal(
            "Immediately", "After 1 minute", "After 5 minutes", "After 30 minutes", "Only when the app closes");
        vm.Relock.Choices.Last().Hint.Should().Be("While Android keeps it open, it stays unlocked.");
        vm.Relock.Choices.Where(c => c.IsSelected).Select(c => c.Value).Should().Equal(5);
        vm.RelockSummary.Should().Be("After 5 minutes");
    }

    [Fact]
    public async Task Choosing_a_relock_writes_the_seeded_key()
    {
        var (vm, _, settings, prefs) = await CreateAsync(DeviceUnlockMode.ScreenLock);

        await vm.Relock.SelectCommand.ExecuteAsync(vm.Relock.Choices.Single(c => c.Value == 1));

        settings.Store["inactivity_timeout_minutes"].Should().Be("1");
        prefs.RelockMinutes.Should().Be(1);
        vm.RelockSummary.Should().Be("After 1 minute");
        vm.Relock.Choices.Where(c => c.IsSelected).Select(c => c.Value).Should().Equal(1);
    }

    [Fact]
    public async Task Hide_in_recents_is_on_by_default_and_writes_its_key()
    {
        var (vm, _, settings, prefs) = await CreateAsync(DeviceUnlockMode.ScreenLock);
        vm.HideInRecents.Should().BeTrue();
        settings.SetCount.Should().Be(0, "leggere la pagina non scrive niente");

        vm.HideInRecents = false;
        await vm.PendingWrite;

        settings.Store["security.hide_in_recents"].Should().Be("false");
        prefs.HideInRecents.Should().BeFalse();
    }

    [Fact]
    public async Task Reminder_choices_and_summary_default_never()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.Biometric);

        vm.Reminder.Title.Should().Be("Practice your passphrase");
        vm.Reminder.Choices.Select(c => c.Value).Should().Equal(0, 7, 14, 30);
        vm.Reminder.Choices.Select(c => c.Title).Should().Equal("Never", "Every week", "Every 2 weeks", "Every month");
        vm.ReminderSummary.Should().Be("Never");
    }

    [Fact]
    public async Task Choosing_a_reminder_writes_the_period_and_the_start()
    {
        var (vm, _, settings, _) = await CreateAsync(DeviceUnlockMode.Biometric);

        await vm.Reminder.SelectCommand.ExecuteAsync(vm.Reminder.Choices.Single(c => c.Value == 14));

        settings.Store["security.passphrase_reminder_days"].Should().Be("14");
        settings.Store.Should().ContainKey("security.passphrase_reminder_last_utc");
        vm.ReminderSummary.Should().Be("Every 2 weeks");
    }

    [Fact]
    public async Task Saved_values_are_shown_not_the_defaults()
    {
        // Il parametro muto: con i valori predefiniti la pagina risponderebbe uguale.
        var settings = new FakeAppSettingService
        {
            Store =
            {
                ["inactivity_timeout_minutes"] = "-1",
                ["security.hide_in_recents"] = "false",
                ["security.passphrase_reminder_days"] = "30",
            },
        };
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.Biometric, settings: settings);

        vm.RelockSummary.Should().Be("Only when the app closes");
        vm.HideInRecents.Should().BeFalse();
        vm.ReminderSummary.Should().Be("Every month");
    }

    [Fact]
    public async Task Change_passphrase_is_there_and_off()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.Biometric);

        vm.CanChangePassphrase.Should().BeFalse();
    }

    [Fact]
    public async Task Italian_labels()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);

        vm.Opening.Choices.Select(c => c.Title).Should().Equal(
            "Con l'impronta", "Col blocco schermo", "Senza chiedere", "Passphrase ogni volta");
        vm.Relock.Choices.Select(c => c.Title).Should().Equal(
            "Subito", "Dopo 1 minuto", "Dopo 5 minuti", "Dopo 30 minuti", "Solo quando l'app si chiude");
        vm.Reminder.Choices.Select(c => c.Title).Should().Equal("Mai", "Ogni settimana", "Ogni 2 settimane", "Ogni mese");
    }
}
