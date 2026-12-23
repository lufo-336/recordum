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

    private const string Right = "correct horse battery staple";

    private sealed record Sut(
        SecuritySettingsViewModel Vm, FakeDeviceKeyAccess Keys, FakeAppSettingService Settings, SecurityPreferences Prefs,
        FakePassphraseCheck Check, FakeClock Clock);

    private static async Task<Sut> CreateSutAsync(
        DeviceUnlockMode mode, DeviceUnlockMode[]? supported = null, FakeAppSettingService? settings = null,
        FakeClock? sharedClock = null, PassphraseAttempts? attempts = null)
    {
        var keys = new FakeDeviceKeyAccess(supported ?? AllModes) { Mode = mode };
        settings ??= new FakeAppSettingService();
        var clock = sharedClock ?? new FakeClock(Now);
        var prefs = new SecurityPreferences(settings, clock);
        await prefs.InitializeAsync();
        var check = new FakePassphraseCheck(Right);
        var vm = new SecuritySettingsViewModel(keys, prefs, check, attempts ?? new PassphraseAttempts(clock));
        await vm.InitializeAsync();
        return new Sut(vm, keys, settings, prefs, check, clock);
    }

    private static async Task<(SecuritySettingsViewModel Vm, FakeDeviceKeyAccess Keys, FakeAppSettingService Settings, SecurityPreferences Prefs)> CreateAsync(
        DeviceUnlockMode mode, DeviceUnlockMode[]? supported = null, FakeAppSettingService? settings = null)
    {
        var s = await CreateSutAsync(mode, supported, settings);
        return (s.Vm, s.Keys, s.Settings, s.Prefs);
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
        keys.ConfirmAnswers.Enqueue(true); // Senza chiedere è più debole: prima la conferma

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
        var (vm, keys, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);
        keys.ConfirmAnswers.Enqueue(true);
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
    // ---- Correzioni del Task 11 (decisioni dell'autore, 2026-11-30) ----

    private static SecurityChoice OpeningOf(SecuritySettingsViewModel vm, DeviceUnlockMode mode) =>
        vm.Opening.Choices.Single(c => c.Value == (int)mode);

    private static List<int> IsSelectedRaised(SecurityChoiceList list)
    {
        var raised = new List<int>();
        foreach (var c in list.Choices)
            c.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SecurityChoice.IsSelected)) raised.Add(c.Value);
            };
        return raised;
    }

    [Fact]
    public async Task Raising_the_protection_does_not_ask()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.ScreenLock);

        await s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Biometric));

        s.Keys.ConfirmCalls.Should().Be(0);
        s.Vm.IsConfirmingPassphrase.Should().BeFalse();
        s.Keys.SetCalls.Should().Equal(DeviceUnlockMode.Biometric);
    }

    [Fact]
    public async Task Lowering_from_screen_lock_asks_the_device_and_a_refusal_changes_nothing()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.ScreenLock);
        var raised = IsSelectedRaised(s.Vm.Opening);
        var made = 0;
        s.Vm.Opening.ChoiceMade += (_, _) => made++;
        s.Keys.ConfirmAnswers.Enqueue(false);

        await s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Remembered));

        s.Keys.ConfirmCalls.Should().Be(1);
        s.Keys.SetCalls.Should().BeEmpty();
        s.Vm.CurrentMode.Should().Be(DeviceUnlockMode.ScreenLock);
        s.Vm.ErrorMessage.Should().BeNull("annullare il riquadro non è un guasto");
        s.Vm.Opening.Choices.Where(c => c.IsSelected).Select(c => c.Value).Should().Equal((int)DeviceUnlockMode.ScreenLock);
        made.Should().Be(0);
        // Review Argon (MEDIA 3): il RadioButton toccato si è già acceso da solo; il ViewModel deve riaffermare la
        // selezione anche se i suoi valori non cambiano, o la pagina resta sul modo rifiutato.
        raised.Should().Contain((int)DeviceUnlockMode.ScreenLock).And.Contain((int)DeviceUnlockMode.Remembered);
    }

    [Fact]
    public async Task Lowering_from_fingerprint_with_the_device_confirmed_rewrites_the_keychain()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.Biometric);
        s.Keys.ConfirmAnswers.Enqueue(true);

        await s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.ScreenLock));

        s.Keys.ConfirmCalls.Should().Be(1);
        s.Keys.SetCalls.Should().Equal(DeviceUnlockMode.ScreenLock);
        s.Vm.CurrentMode.Should().Be(DeviceUnlockMode.ScreenLock);
    }

    [Fact]
    public async Task A_failed_change_reasserts_the_selection_for_the_page()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.ScreenLock);
        s.Keys.ThrowOnSet = new InvalidOperationException("keystore");
        var raised = IsSelectedRaised(s.Vm.Opening);

        await s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.PassphraseEachTime));

        s.Vm.ErrorMessage.Should().NotBeNullOrEmpty();
        raised.Should().Contain((int)DeviceUnlockMode.ScreenLock).And.Contain((int)DeviceUnlockMode.PassphraseEachTime);
    }

    [Fact]
    public async Task Lowering_from_passphrase_every_time_asks_the_passphrase_not_the_device()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime);

        var selecting = s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Biometric));

        selecting.IsCompleted.Should().BeFalse("aspetta la passphrase");
        s.Vm.IsConfirmingPassphrase.Should().BeTrue();
        s.Keys.ConfirmCalls.Should().Be(0);

        s.Vm.ConfirmPassphrase = "not it at all";
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsConfirmingPassphrase.Should().BeTrue("sbagliata: il foglio resta");
        s.Vm.ConfirmErrorMessage.Should().Be("Wrong passphrase. Try again.");
        s.Vm.ConfirmPassphrase.Should().BeEmpty();
        selecting.IsCompleted.Should().BeFalse();

        s.Vm.ConfirmPassphrase = Right;
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        await selecting;

        s.Vm.IsConfirmingPassphrase.Should().BeFalse();
        s.Vm.ConfirmErrorMessage.Should().BeNull();
        s.Vm.ConfirmPassphrase.Should().BeEmpty();
        s.Keys.SetCalls.Should().Equal(DeviceUnlockMode.Biometric);
        s.Vm.CurrentMode.Should().Be(DeviceUnlockMode.Biometric);
        s.Check.Asked.Should().Equal("not it at all", Right);
    }

    [Fact]
    public async Task Cancelling_the_passphrase_changes_nothing()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime);
        var raised = IsSelectedRaised(s.Vm.Opening);

        var selecting = s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Remembered));
        s.Vm.ConfirmPassphrase = "half typed";
        s.Vm.CancelConfirmCommand.Execute(null);
        await selecting;

        s.Vm.IsConfirmingPassphrase.Should().BeFalse();
        s.Vm.ConfirmPassphrase.Should().BeEmpty();
        s.Keys.SetCalls.Should().BeEmpty();
        s.Vm.CurrentMode.Should().Be(DeviceUnlockMode.PassphraseEachTime);
        raised.Should().Contain((int)DeviceUnlockMode.PassphraseEachTime);
    }

    [Fact]
    public async Task Five_wrong_passphrases_on_the_sheet_make_it_wait()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime);
        var selecting = s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Remembered));

        for (var i = 0; i < 5; i++)
        {
            s.Vm.ConfirmPassphrase = "wrong wrong wrong";
            await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        }
        s.Vm.ConfirmErrorMessage.Should().Be("Too many wrong attempts. Try again in 30 s.");

        s.Vm.ConfirmPassphrase = Right;
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        s.Check.Asked.Should().HaveCount(5, "durante l'attesa non si controlla");
        s.Vm.IsConfirmingPassphrase.Should().BeTrue();

        s.Clock.Advance(TimeSpan.FromSeconds(30));
        s.Vm.ConfirmPassphrase = Right;
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        await selecting;
        s.Keys.SetCalls.Should().Equal(DeviceUnlockMode.Remembered);
    }

    [Fact]
    public async Task A_longer_relock_asks_and_a_refusal_keeps_the_old_one()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.ScreenLock);
        var raised = IsSelectedRaised(s.Vm.Relock);
        s.Keys.ConfirmAnswers.Enqueue(false);

        await s.Vm.Relock.SelectCommand.ExecuteAsync(s.Vm.Relock.Choices.Single(c => c.Value == -1));

        s.Keys.ConfirmCalls.Should().Be(1);
        s.Prefs.RelockMinutes.Should().Be(5);
        s.Settings.SetCount.Should().Be(0);
        s.Vm.RelockSummary.Should().Be("After 5 minutes");
        raised.Should().Contain(5);
    }

    [Fact]
    public async Task A_longer_relock_confirmed_is_saved_and_a_shorter_one_does_not_ask()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.Biometric);
        s.Keys.ConfirmAnswers.Enqueue(true);

        await s.Vm.Relock.SelectCommand.ExecuteAsync(s.Vm.Relock.Choices.Single(c => c.Value == 30));
        s.Prefs.RelockMinutes.Should().Be(30);

        await s.Vm.Relock.SelectCommand.ExecuteAsync(s.Vm.Relock.Choices.Single(c => c.Value == 0));
        s.Prefs.RelockMinutes.Should().Be(0);
        s.Keys.ConfirmCalls.Should().Be(1, "accorciare alza la protezione");
    }

    [Fact]
    public async Task A_longer_relock_with_passphrase_every_time_asks_the_passphrase()
    {
        var s = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime);

        var selecting = s.Vm.Relock.SelectCommand.ExecuteAsync(s.Vm.Relock.Choices.Single(c => c.Value == 30));
        s.Vm.IsConfirmingPassphrase.Should().BeTrue();
        s.Vm.ConfirmPassphrase = Right;
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        await selecting;

        s.Prefs.RelockMinutes.Should().Be(30);
        s.Keys.ConfirmCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_recents_row_shows_only_where_the_phone_can_hide_the_preview(bool can)
    {
        // Sotto Android 13 (API 33) l'anteprima nelle recenti non si copre senza FLAG_SECURE, che bloccherebbe gli
        // screenshot (spec §8.4): la riga non promette quello che non sa fare.
        var keys = new FakeDeviceKeyAccess(AllModes) { Mode = DeviceUnlockMode.ScreenLock, CanHideInRecents = can };
        var clock = new FakeClock(Now);
        var prefs = new SecurityPreferences(new FakeAppSettingService(), clock);
        await prefs.InitializeAsync();
        var vm = new SecuritySettingsViewModel(keys, prefs, new FakePassphraseCheck(Right), new PassphraseAttempts(clock));
        await vm.InitializeAsync();

        vm.ShowsHideInRecents.Should().Be(can);
    }

    [Fact]
    public async Task Italian_confirm_texts()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var s = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime);
        _ = s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Remembered));

        s.Vm.ConfirmPassphrase = "sbagliata davvero";
        await s.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);

        s.Vm.ConfirmErrorMessage.Should().Be("Passphrase errata. Riprova.");
        Strings.Security_Confirm_Title.Should().Be("Conferma che sei tu");
        s.Vm.CancelConfirmCommand.Execute(null);
    }

    [Fact]
    public async Task The_wait_survives_reopening_the_page()
    {
        // Revisione di sicurezza: il ViewModel è transient; chiudere e riaprire Sicurezza non deve azzerare il conto.
        var clock = new FakeClock(Now);
        var attempts = new PassphraseAttempts(clock);
        var first = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime, sharedClock: clock, attempts: attempts);
        _ = first.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(first.Vm, DeviceUnlockMode.Remembered));
        for (var i = 0; i < 5; i++)
        {
            first.Vm.ConfirmPassphrase = "wrong wrong wrong";
            await first.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);
        }
        first.Vm.CancelConfirmCommand.Execute(null);

        var second = await CreateSutAsync(DeviceUnlockMode.PassphraseEachTime, sharedClock: clock, attempts: attempts);
        _ = second.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(second.Vm, DeviceUnlockMode.Remembered));
        second.Vm.ConfirmPassphrase = Right;
        await second.Vm.ConfirmPassphraseCommand.ExecuteAsync(null);

        second.Check.Asked.Should().BeEmpty();
        second.Vm.ConfirmErrorMessage.Should().Be("Too many wrong attempts. Try again in 30 s.");
        second.Vm.CancelConfirmCommand.Execute(null);
    }

    [Fact]
    public async Task A_failing_device_prompt_keeps_the_old_mode_and_says_so()
    {
        // Review Sonnet (BASSA): un guasto del Keystore nel riquadro usciva dal comando senza riaffermare la scelta.
        var s = await CreateSutAsync(DeviceUnlockMode.ScreenLock);
        s.Keys.ThrowOnConfirm = new InvalidOperationException("keystore");
        var raised = IsSelectedRaised(s.Vm.Opening);

        await s.Vm.Opening.SelectCommand.ExecuteAsync(OpeningOf(s.Vm, DeviceUnlockMode.Remembered));

        s.Keys.SetCalls.Should().BeEmpty();
        s.Vm.CurrentMode.Should().Be(DeviceUnlockMode.ScreenLock);
        s.Vm.ErrorMessage.Should().Be("Couldn't change how Recordum opens. Nothing was changed; try again.");
        raised.Should().Contain((int)DeviceUnlockMode.ScreenLock);
    }

    // ---- Impostazioni › Sicurezza sul computer (piano 2026-12-22, task 1) ----

    private static async Task<SecuritySettingsViewModel> OnTheComputerAsync(DeviceUnlockMode mode, params DeviceUnlockMode[] supported)
    {
        var clock = new FakeClock(Now);
        var vm = new SecuritySettingsViewModel(
            new FakeDeviceKeyAccess(supported) { Mode = mode, CanHideInRecents = false },
            new SecurityPreferences(new FakeAppSettingService(), clock), new FakePassphraseCheck(Right), new PassphraseAttempts(clock),
            SecuritySurface.Computer);
        await vm.InitializeAsync();
        return vm;
    }

    [Fact]
    public async Task On_the_computer_the_page_offers_only_how_Recordum_opens()
    {
        // Il blocco al rientro, le app recenti e il ripasso li applica la testa del telefono: qui sarebbero scelte senza effetto.
        var vm = await OnTheComputerAsync(DeviceUnlockMode.PassphraseEachTime, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime);

        vm.ShowsWhileUsing.Should().BeFalse();
        vm.ShowsRelock.Should().BeFalse();
        vm.ShowsHideInRecents.Should().BeFalse();
        vm.OpeningNote.Should().BeNull("si può scegliere");
        vm.Opening.Choices.Select(c => c.Value).Should().Equal((int)DeviceUnlockMode.Remembered, (int)DeviceUnlockMode.PassphraseEachTime);
        vm.ConfirmsOnPage.Should().BeTrue("il computer non ha il foglio dal basso");
    }

    [Theory]
    [InlineData("en-US", "phone")]
    [InlineData("it-IT", "telefono")]
    public async Task On_the_computer_no_line_talks_about_a_phone(string culture, string word)
    {
        Strings.Culture = CultureInfo.GetCultureInfo(culture);
        var vm = await OnTheComputerAsync(DeviceUnlockMode.Remembered, DeviceUnlockMode.Remembered, DeviceUnlockMode.PassphraseEachTime);

        vm.Opening.Choices.Select(c => $"{c.Title} {c.Hint}").Should().NotContain(t => t.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task On_Windows_a_line_says_that_the_account_opens_the_data()
    {
        var vm = await OnTheComputerAsync(DeviceUnlockMode.PassphraseEachTime);   // DPAPI: nessun modo da scegliere

        vm.Opening.Choices.Should().BeEmpty();
        vm.OpeningNote.Should().Be(Strings.Security_Opening_WindowsAccount);
    }

    [Fact]
    public async Task Without_a_keyring_the_page_says_why_there_is_nothing_to_choose()
    {
        var vm = await OnTheComputerAsync(DeviceUnlockMode.PassphraseEachTime, DeviceUnlockMode.PassphraseEachTime);

        vm.Opening.Choices.Should().BeEmpty("una scelta sola non è una scelta");
        vm.OpeningNote.Should().Be(Strings.Security_Opening_NoKeyring);
    }

    [Fact]
    public async Task On_the_phone_the_page_stays_whole()
    {
        var (vm, _, _, _) = await CreateAsync(DeviceUnlockMode.ScreenLock);

        vm.ShowsWhileUsing.Should().BeTrue();
        vm.ShowsRelock.Should().BeTrue();
        vm.OpeningNote.Should().BeNull();
        vm.ConfirmsOnPage.Should().BeFalse("sul telefono c'è il foglio dal basso");
    }
}
