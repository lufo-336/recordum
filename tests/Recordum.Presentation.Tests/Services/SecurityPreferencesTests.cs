using System.Globalization;
using FluentAssertions;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Xunit;

namespace Recordum.Presentation.Tests.Services;

/// <summary>Le tre impostazioni di Sicurezza del dispositivo (spec telefono §8.4): chiavi locali di <c>app_settings</c>,
/// assenti = predefinite (5 minuti, recenti coperte, ripasso spento).</summary>
public class SecurityPreferencesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Absent_keys_give_the_defaults_and_write_nothing()
    {
        var settings = new FakeAppSettingService();
        var sut = new SecurityPreferences(settings, new FakeClock(Now));

        await sut.InitializeAsync();

        sut.RelockMinutes.Should().Be(5);
        sut.HideInRecents.Should().BeTrue();
        sut.ReminderDays.Should().Be(0);
        sut.ReminderLastUtc.Should().BeNull();
        settings.SetCount.Should().Be(0);
    }

    [Fact]
    public async Task Reads_the_saved_values()
    {
        var settings = new FakeAppSettingService
        {
            Store =
            {
                [SecurityPreferences.RelockKey] = "1",
                [SecurityPreferences.HideInRecentsKey] = "false",
                [SecurityPreferences.ReminderDaysKey] = "14",
                [SecurityPreferences.ReminderLastKey] = Now.AddDays(-3).ToString("O", CultureInfo.InvariantCulture),
            },
        };
        var sut = new SecurityPreferences(settings, new FakeClock(Now));

        await sut.InitializeAsync();

        sut.RelockMinutes.Should().Be(1);
        sut.HideInRecents.Should().BeFalse();
        sut.ReminderDays.Should().Be(14);
        sut.ReminderLastUtc.Should().Be(Now.AddDays(-3));
    }

    [Fact]
    public void Relock_key_is_the_seeded_inactivity_timeout()
    {
        // La chiave esiste già nel seed (locale, "5"): niente chiave nuova per lo stesso concetto.
        SecurityPreferences.RelockKey.Should().Be("inactivity_timeout_minutes");
    }

    [Theory]
    [InlineData(SecurityPreferences.RelockKey, "7")]        // non è una delle scelte
    [InlineData(SecurityPreferences.RelockKey, "abc")]
    [InlineData(SecurityPreferences.ReminderDaysKey, "3")]
    [InlineData(SecurityPreferences.HideInRecentsKey, "maybe")]
    public async Task Unknown_values_fall_back_to_the_defaults(string key, string value)
    {
        var settings = new FakeAppSettingService { Store = { [key] = value } };
        var sut = new SecurityPreferences(settings, new FakeClock(Now));

        await sut.InitializeAsync();

        sut.RelockMinutes.Should().Be(5);
        sut.HideInRecents.Should().BeTrue();
        sut.ReminderDays.Should().Be(0);
    }

    [Fact]
    public async Task Setters_write_the_keys_and_raise_Changed()
    {
        var settings = new FakeAppSettingService();
        var sut = new SecurityPreferences(settings, new FakeClock(Now));
        await sut.InitializeAsync();
        var changed = 0;
        sut.Changed += (_, _) => changed++;

        await sut.SetRelockMinutesAsync(-1);
        await sut.SetHideInRecentsAsync(false);

        settings.Store[SecurityPreferences.RelockKey].Should().Be("-1");
        settings.Store[SecurityPreferences.HideInRecentsKey].Should().Be("false");
        sut.RelockMinutes.Should().Be(-1);
        sut.HideInRecents.Should().BeFalse();
        changed.Should().Be(2);
    }

    [Fact]
    public async Task Setting_the_same_value_writes_nothing()
    {
        var settings = new FakeAppSettingService();
        var sut = new SecurityPreferences(settings, new FakeClock(Now));
        await sut.InitializeAsync();
        var changed = 0;
        sut.Changed += (_, _) => changed++;

        await sut.SetRelockMinutesAsync(5);
        await sut.SetHideInRecentsAsync(true);

        settings.SetCount.Should().Be(0);
        changed.Should().Be(0);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-5)]
    public async Task Relock_outside_the_choices_is_rejected(int minutes)
    {
        var sut = new SecurityPreferences(new FakeAppSettingService(), new FakeClock(Now));
        await sut.InitializeAsync();

        await sut.Invoking(s => s.SetRelockMinutesAsync(minutes).AsTask())
            .Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task Turning_the_reminder_on_starts_counting_from_now()
    {
        // Piano: "lastCheckUtc null = mai controllato (si conta dall'accensione, che scrive lastCheck)".
        var settings = new FakeAppSettingService();
        var sut = new SecurityPreferences(settings, new FakeClock(Now));
        await sut.InitializeAsync();

        await sut.SetReminderDaysAsync(14);

        sut.ReminderDays.Should().Be(14);
        sut.ReminderLastUtc.Should().Be(Now);
        settings.Store[SecurityPreferences.ReminderDaysKey].Should().Be("14");
        DateTimeOffset.Parse(settings.Store[SecurityPreferences.ReminderLastKey], CultureInfo.InvariantCulture)
            .Should().Be(Now);
    }

    [Fact]
    public async Task Changing_the_period_of_a_reminder_already_on_keeps_the_last_check()
    {
        var last = Now.AddDays(-10);
        var settings = new FakeAppSettingService
        {
            Store =
            {
                [SecurityPreferences.ReminderDaysKey] = "14",
                [SecurityPreferences.ReminderLastKey] = last.ToString("O", CultureInfo.InvariantCulture),
            },
        };
        var sut = new SecurityPreferences(settings, new FakeClock(Now));
        await sut.InitializeAsync();

        await sut.SetReminderDaysAsync(7);

        sut.ReminderLastUtc.Should().Be(last, "passare da 2 settimane a 1 non azzera il conto");
    }

    [Fact]
    public async Task MarkReminderChecked_writes_now()
    {
        var clock = new FakeClock(Now);
        var settings = new FakeAppSettingService();
        var sut = new SecurityPreferences(settings, clock);
        await sut.InitializeAsync();
        clock.Advance(TimeSpan.FromDays(20));

        await sut.MarkReminderCheckedAsync();

        sut.ReminderLastUtc.Should().Be(Now.AddDays(20));
        settings.Store.Should().ContainKey(SecurityPreferences.ReminderLastKey);
    }
}
