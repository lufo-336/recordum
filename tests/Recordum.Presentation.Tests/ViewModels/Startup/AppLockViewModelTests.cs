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

    private sealed record Sut(AppLockViewModel Vm, FakeDeviceKeyAccess Keys, FakePassphraseCheck Check, FakeClock Clock, SecurityPreferences Prefs);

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
        var vm = new AppLockViewModel(keys, check, prefs, clock, new PassphraseAttempts(clock));
        if (arm) vm.Arm();
        return new Sut(vm, keys, check, clock, prefs);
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

    [Fact]
    public async Task Leaving_while_the_fingerprint_is_asked_asks_for_it_again_on_return()
    {
        // Visto sul Galaxy il 2026-12-24: con «Subito», il secondo selettore di file annullava la richiesta e al ritorno restava solo il campo
        // della passphrase, che l'autore ha preso per quella dei backup.
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
        var fromFirstPicker = AwayAsync(s, TimeSpan.FromSeconds(8));
        s.Vm.OnPaused();                          // si apre il secondo selettore
        s.Keys.PendingConfirm.SetResult(false);   // e Android annulla il riquadro
        await fromFirstPicker;
        s.Clock.Advance(TimeSpan.FromSeconds(11));
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();

        var back = s.Vm.OnResumedAsync();

        s.Keys.ConfirmCalls.Should().Be(2);
        s.Keys.PendingConfirm.SetResult(true);
        await back;
        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Coming_back_to_a_locked_app_asks_for_the_fingerprint_again()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 5);
        await AwayAsync(s, TimeSpan.FromMinutes(6));   // riquadro annullato dall'utente: si resta dietro il velo
        s.Keys.ConfirmAnswers.Enqueue(true);

        await AwayAsync(s, TimeSpan.FromSeconds(20));

        s.Keys.ConfirmCalls.Should().Be(2);
        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task A_prompt_that_pauses_the_app_does_not_come_back_forever_when_declined()
    {
        // Dove il PIN è un'activity di sistema, il riquadro mette in pausa l'app: annullarlo somiglia a un'uscita. Deve restare la strada
        // della passphrase.
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
        var running = AwayAsync(s, TimeSpan.FromSeconds(10));

        for (var i = 0; i < 4; i++)
        {
            s.Vm.OnPaused();
            var shown = s.Keys.PendingConfirm;
            s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
            shown.SetResult(false);
            await running;
            var before = s.Keys.ConfirmCalls;
            running = s.Vm.OnResumedAsync();
            if (s.Keys.ConfirmCalls == before) break;
        }

        running.IsCompleted.Should().BeTrue("non c'è più un riquadro davanti al campo della passphrase");
        s.Keys.ConfirmCalls.Should().BeLessThanOrEqualTo(2);
        s.Vm.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task A_prompt_that_pauses_and_resumes_the_app_before_answering_is_not_a_way_out()
    {
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
        var running = AwayAsync(s, TimeSpan.FromSeconds(10));
        s.Vm.OnPaused();
        await s.Vm.OnResumedAsync();              // l'activity torna prima della risposta
        s.Keys.PendingConfirm.SetResult(false);
        await running;

        await s.Vm.OnResumedAsync();

        s.Keys.ConfirmCalls.Should().Be(1);
        s.Vm.IsLocked.Should().BeTrue();
    }

    // ---- Correzioni del Task 11: review Argon (corse pausa/ripresa) e attesa dopo gli errori ----

    [Fact]
    public async Task A_passphrase_that_finishes_in_the_background_still_counts_the_time_away()
    {
        // Argon2id dura ~1 s: l'utente invia la passphrase e spegne lo schermo prima che finisca. Sbloccata in secondo
        // piano, al rientro dopo ore deve ritrovare il velo.
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 5);
        await AwayAsync(s, TimeSpan.FromMinutes(10));
        s.Vm.IsLocked.Should().BeTrue();

        s.Check.Pending = new TaskCompletionSource();
        s.Vm.Passphrase = Right;
        var unlocking = s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.OnPaused();                         // schermo spento mentre Argon2id lavora
        s.Check.Pending.SetResult();
        await unlocking;
        s.Vm.IsLocked.Should().BeFalse("la passphrase era giusta");

        s.Clock.Advance(TimeSpan.FromHours(3));
        await s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeTrue("tre ore fuori, il velo torna");
    }

    [Theory]
    [InlineData(5, 180, true)]    // tre ore dopo può averlo in mano un altro
    [InlineData(5, 1, false)]
    [InlineData(0, 1, true)]      // «Subito»: ogni uscita conta
    [InlineData(-1, 180, false)]  // «Solo alla chiusura»
    public async Task A_check_still_running_on_return_counts_the_time_away(int relockMinutes, int minutesAway, bool locked)
    {
        // Spento lo schermo appena premuto «Sblocca», Android può fermare il processo a metà del controllo: finisce al rientro, ore dopo.
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 5);
        await AwayAsync(s, TimeSpan.FromMinutes(10));
        await s.Prefs.SetRelockMinutesAsync(relockMinutes);
        s.Vm.IsLocked.Should().BeTrue();

        s.Check.Pending = new TaskCompletionSource();
        s.Vm.Passphrase = Right;
        var unlocking = s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        await AwayAsync(s, TimeSpan.FromMinutes(minutesAway));
        s.Check.Pending.SetResult();
        await unlocking;

        s.Vm.IsLocked.Should().Be(locked);
        s.Keys.ConfirmCalls.Should().Be(locked ? 2 : 1, "se resta bloccata, l'impronta si richiede come a ogni rientro");
    }

    [Fact]
    public async Task Time_away_during_a_wrong_passphrase_does_not_weigh_on_the_next_one()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 5);
        await AwayAsync(s, TimeSpan.FromMinutes(10));

        s.Check.Pending = new TaskCompletionSource();
        s.Vm.Passphrase = "sbagliata";
        var checking = s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        await AwayAsync(s, TimeSpan.FromHours(3));
        s.Check.Pending.SetResult();
        await checking;
        s.Vm.IsLocked.Should().BeTrue();

        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse("chi la scrive adesso è qui adesso");
    }

    [Fact]
    public async Task A_pause_during_the_mode_read_does_not_lock_a_paused_activity()
    {
        // Review Argon, scenario 2: OnPaused mentre OnResumedAsync aspetta GetModeAsync. Non si apre il riquadro con
        // l'activity in pausa; si decide al rientro vero, contando dalla prima uscita.
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 5);
        s.Keys.PendingGetMode = new TaskCompletionSource<DeviceUnlockMode>();
        s.Vm.OnPaused();
        s.Clock.Advance(TimeSpan.FromMinutes(6));
        var resumed = s.Vm.OnResumedAsync();     // 6 min: oltre il tempo, ma la lettura del modo è lenta
        s.Vm.OnPaused();                         // di nuovo fuori prima che la lettura finisca
        s.Keys.PendingGetMode.SetResult(DeviceUnlockMode.Biometric);
        await resumed;

        s.Vm.IsLocked.Should().BeFalse("l'activity è in pausa: niente velo né riquadro adesso");
        s.Keys.ConfirmCalls.Should().Be(0);

        s.Keys.PendingGetMode = null;
        s.Clock.Advance(TimeSpan.FromSeconds(10));
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();
        var back = s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeTrue("si conta dalla prima uscita (6 min 10 s), non dalla seconda (10 s)");
        s.Keys.ConfirmCalls.Should().Be(1);
        s.Keys.PendingConfirm.SetResult(true);
        await back;
    }

    [Fact]
    public async Task A_prompt_opened_elsewhere_does_not_count_as_leaving()
    {
        // Impostazioni › Sicurezza chiede l'impronta per abbassare la protezione: il riquadro di sistema mette in pausa
        // l'activity. Con "Subito" il velo non deve chiudersi sopra la pagina appena confermata.
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();

        var confirming = s.Keys.ConfirmUserAsync();
        s.Vm.OnPaused();
        s.Clock.Advance(TimeSpan.FromSeconds(8));
        s.Keys.PendingConfirm.SetResult(true);
        await confirming;
        await s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeFalse();
    }

    private static async Task WrongAsync(Sut s, int times)
    {
        for (var i = 0; i < times; i++)
        {
            s.Vm.Passphrase = "wrong wrong wrong";
            await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        }
    }

    [Fact]
    public async Task Four_wrong_passphrases_cost_nothing_the_fifth_makes_it_wait()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 1);
        await AwayAsync(s, TimeSpan.FromMinutes(2));

        await WrongAsync(s, 4);
        s.Vm.ErrorMessage.Should().Be("Wrong passphrase. Try again.");

        await WrongAsync(s, 1);
        s.Vm.ErrorMessage.Should().Be("Too many wrong attempts. Try again in 30 s.");
        s.Check.Asked.Should().HaveCount(5);

        // Durante l'attesa la passphrase, anche giusta, non arriva al controllo (niente Argon2id, niente sblocco).
        s.Clock.Advance(TimeSpan.FromSeconds(10));
        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeTrue();
        s.Check.Asked.Should().HaveCount(5);
        s.Vm.ErrorMessage.Should().Be("Too many wrong attempts. Try again in 20 s.");
        s.Vm.Passphrase.Should().BeEmpty();

        s.Clock.Advance(TimeSpan.FromSeconds(20));
        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task The_wait_doubles_and_a_success_resets_the_count()
    {
        var s = await CreateAsync(DeviceUnlockMode.PassphraseEachTime, relockMinutes: 1);
        await AwayAsync(s, TimeSpan.FromMinutes(2));
        await WrongAsync(s, 5);
        s.Clock.Advance(TimeSpan.FromSeconds(30));

        await WrongAsync(s, 1);
        s.Vm.ErrorMessage.Should().Be("Too many wrong attempts. Try again in 60 s.");

        s.Clock.Advance(TimeSpan.FromSeconds(60));
        s.Vm.Passphrase = Right;
        await s.Vm.UnlockWithPassphraseCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse();

        await AwayAsync(s, TimeSpan.FromMinutes(2));
        await WrongAsync(s, 1);
        s.Vm.ErrorMessage.Should().Be("Wrong passphrase. Try again.", "lo sblocco riuscito azzera il conto");
    }

    [Fact]
    public async Task An_unlock_with_the_fingerprint_also_resets_the_count()
    {
        var s = await CreateAsync(DeviceUnlockMode.Biometric, relockMinutes: 1);
        s.Keys.ConfirmAnswers.Enqueue(false);
        await AwayAsync(s, TimeSpan.FromMinutes(2));
        await WrongAsync(s, 4);

        s.Keys.ConfirmAnswers.Enqueue(true);
        await s.Vm.UnlockWithDeviceCommand.ExecuteAsync(null);
        s.Vm.IsLocked.Should().BeFalse();

        s.Keys.ConfirmAnswers.Enqueue(false);
        await AwayAsync(s, TimeSpan.FromMinutes(2));
        await WrongAsync(s, 1);
        s.Vm.ErrorMessage.Should().Be("Wrong passphrase. Try again.");
    }

    [Fact]
    public async Task Leaving_with_a_prompt_from_elsewhere_still_open_locks_on_return()
    {
        // Revisione di sicurezza: il riquadro chiesto da Impostazioni è aperto, l'utente va alla Home del telefono e
        // torna ore dopo. Il riquadro gode al massimo di un minuto di grazia, poi conta come un'uscita.
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 0);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();

        var confirming = s.Keys.ConfirmUserAsync();
        s.Vm.OnPaused();
        s.Clock.Advance(TimeSpan.FromHours(2));
        s.Keys.PendingConfirm.SetResult(false);    // il sistema chiude il riquadro andando in secondo piano
        await confirming;
        s.Keys.PendingConfirm = null;
        await s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task A_long_prompt_from_elsewhere_uses_the_longer_of_one_minute_and_the_timeout()
    {
        var s = await CreateAsync(DeviceUnlockMode.ScreenLock, relockMinutes: 5);
        s.Keys.PendingConfirm = new TaskCompletionSource<bool>();

        var confirming = s.Keys.ConfirmUserAsync();
        s.Vm.OnPaused();
        s.Clock.Advance(TimeSpan.FromMinutes(3));
        s.Keys.PendingConfirm.SetResult(true);
        await confirming;
        await s.Vm.OnResumedAsync();

        s.Vm.IsLocked.Should().BeFalse("3 minuti stanno sotto i 5 scelti");
    }
}
