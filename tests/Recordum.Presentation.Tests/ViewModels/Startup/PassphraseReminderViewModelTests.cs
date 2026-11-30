using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Startup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Startup;

/// <summary>Il ripasso della passphrase (schermo 1d, spec §8.4): dopo lo sblocco, una volta per periodo.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class PassphraseReminderViewModelTests : IDisposable
{
    private const string Right = "correct horse battery staple";
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly CultureInfo? _previous = Strings.Culture;

    public PassphraseReminderViewModelTests() => Strings.Culture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose() => Strings.Culture = _previous;

    private sealed record Sut(
        PassphraseReminderViewModel Vm, FakePassphraseCheck Check, SecurityPreferences Prefs,
        FakeDeviceKeyAccess Keys, FakeClock Clock, FakeAppSettingService Settings);

    private static async Task<Sut> CreateAsync(int reminderDays, int daysSinceLast,
        DeviceUnlockMode mode = DeviceUnlockMode.Biometric)
    {
        var settings = new FakeAppSettingService
        {
            Store =
            {
                [SecurityPreferences.ReminderDaysKey] = reminderDays.ToString(CultureInfo.InvariantCulture),
                [SecurityPreferences.ReminderLastKey] = Start.ToString("O", CultureInfo.InvariantCulture),
            },
        };
        var clock = new FakeClock(Start.AddDays(daysSinceLast));
        var prefs = new SecurityPreferences(settings, clock);
        await prefs.InitializeAsync();
        var keys = new FakeDeviceKeyAccess(DeviceUnlockMode.Biometric, DeviceUnlockMode.PassphraseEachTime) { Mode = mode };
        var check = new FakePassphraseCheck(Right);
        return new Sut(new PassphraseReminderViewModel(check, prefs, keys, clock, new PassphraseAttempts(clock)), check, prefs, keys, clock, settings);
    }

    [Theory]
    [InlineData(14, 13, false)]
    [InlineData(14, 14, true)]
    [InlineData(0, 400, false)]
    public async Task IsDue_follows_the_period(int days, int since, bool expected)
    {
        var s = await CreateAsync(days, since);

        (await s.Vm.IsDueAsync()).Should().Be(expected);
    }

    [Fact]
    public async Task Not_due_when_the_passphrase_is_typed_every_time()
    {
        // Chi la scrive a ogni apertura non ha niente da ripassare.
        var s = await CreateAsync(7, 30, DeviceUnlockMode.PassphraseEachTime);

        (await s.Vm.IsDueAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task The_right_passphrase_says_so_and_restarts_the_period()
    {
        var s = await CreateAsync(14, 20);
        s.Vm.Passphrase = Right;

        await s.Vm.CheckCommand.ExecuteAsync(null);

        s.Vm.IsConfirmed.Should().BeTrue();
        s.Vm.IsWrong.Should().BeFalse();
        s.Vm.Message.Should().Be("That's the one.");
        s.Vm.Passphrase.Should().BeEmpty("la passphrase non resta in un campo dopo il controllo");
        s.Prefs.ReminderLastUtc.Should().Be(s.Clock.UtcNow);
        (await s.Vm.IsDueAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task A_wrong_passphrase_says_so_and_leaves_the_period()
    {
        var s = await CreateAsync(14, 20);
        s.Vm.Passphrase = "not the passphrase at all";

        await s.Vm.CheckCommand.ExecuteAsync(null);

        s.Vm.IsConfirmed.Should().BeFalse();
        s.Vm.IsWrong.Should().BeTrue();
        s.Vm.Message.Should().Be("That's not it. Try again.");
        s.Vm.Passphrase.Should().BeEmpty();
        s.Prefs.ReminderLastUtc.Should().Be(Start, "una passphrase sbagliata non conta come ripasso");
        s.Settings.SetCount.Should().Be(0);
    }

    [Fact]
    public async Task An_empty_field_does_not_ask_the_check()
    {
        var s = await CreateAsync(14, 20);

        await s.Vm.CheckCommand.ExecuteAsync(null);

        s.Check.Asked.Should().BeEmpty();
        s.Vm.Message.Should().BeNull();
    }

    [Fact]
    public async Task Not_now_restarts_the_period_and_closes()
    {
        var s = await CreateAsync(14, 20);
        var closed = 0;
        s.Vm.Closed += (_, _) => closed++;
        s.Vm.Passphrase = "half typed"; // review Argon (BASSA): quello che si è scritto non resta in memoria

        await s.Vm.NotNowCommand.ExecuteAsync(null);

        closed.Should().Be(1);
        s.Prefs.ReminderLastUtc.Should().Be(s.Clock.UtcNow);
        s.Vm.Passphrase.Should().BeEmpty();
    }

    [Fact]
    public async Task Done_after_the_right_passphrase_closes()
    {
        var s = await CreateAsync(14, 20);
        var closed = 0;
        s.Vm.Closed += (_, _) => closed++;
        s.Vm.Passphrase = Right;
        await s.Vm.CheckCommand.ExecuteAsync(null);
        closed.Should().Be(0, "il messaggio \"È quella giusta\" resta finché non si tocca OK");

        s.Vm.DoneCommand.Execute(null);

        closed.Should().Be(1);
    }

    [Fact]
    public async Task Italian_messages()
    {
        Strings.Culture = CultureInfo.GetCultureInfo("it-IT");
        var s = await CreateAsync(14, 20);
        s.Vm.Passphrase = "sbagliata sbagliata";

        await s.Vm.CheckCommand.ExecuteAsync(null);

        s.Vm.Message.Should().Be("Non è questa. Riprova.");
    }

    [Fact]
    public async Task Five_wrong_passphrases_make_the_reminder_wait_too()
    {
        // Revisione di sicurezza: il ripasso è un'altra porta per provare passphrase, con lo stesso limite del velo.
        var s = await CreateAsync(14, 20);
        for (var i = 0; i < 5; i++)
        {
            s.Vm.Passphrase = "wrong wrong wrong";
            await s.Vm.CheckCommand.ExecuteAsync(null);
        }
        s.Vm.Message.Should().Be("Too many wrong attempts. Try again in 30 s.");

        s.Vm.Passphrase = Right;
        await s.Vm.CheckCommand.ExecuteAsync(null);
        s.Check.Asked.Should().HaveCount(5);
        s.Vm.IsConfirmed.Should().BeFalse();
    }
}
