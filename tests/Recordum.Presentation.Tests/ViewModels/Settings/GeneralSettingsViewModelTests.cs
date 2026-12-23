using System.Globalization;
using FluentAssertions;
using Recordum.Core.Enums;
using Recordum.Plugins.Contracts.Events;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Settings;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Settings;

/// <summary>Impostazioni › Generale: lingua, formato e inizio della giornata.</summary>
[Collection(ProcessGlobalCultureCollection.Name)]
public sealed class GeneralSettingsViewModelTests : IDisposable
{
    private readonly CultureScope _culture = new("it-IT");

    public void Dispose() => _culture.Dispose();

    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private sealed record Sut(GeneralSettingsViewModel Vm, FakeAppSettingService Settings, FakeEventBus Events);

    /// <summary>Un computer in italiano, salvo diversa indicazione: le due culture di sistema arrivano dal test, mai
    /// dalla macchina che lo esegue.</summary>
    private static async Task<Sut> CreateAsync(
        CultureInfo? system = null, FakeClock? clock = null, params (string Key, string Value)[] saved)
    {
        var settings = new FakeAppSettingService();
        foreach (var (key, value) in saved) settings.Store[key] = value;
        var events = new FakeEventBus();
        var cultures = new CultureService(settings, systemLanguage: system ?? Italian, systemFormat: system ?? Italian);
        var vm = new GeneralSettingsViewModel(settings, cultures, clock ?? new FakeClock(), events);
        await vm.LoadAsync();
        return new Sut(vm, settings, events);
    }

    [Fact]
    public async Task Loading_shows_what_is_saved_and_writes_nothing()
    {
        var s = await CreateAsync(saved: [("ui.language", "English"), ("ui.format", "Italian"), ("daily_reset_time", "04:00")]);

        s.Vm.UiLanguage.Should().Be(AppCulture.English);
        s.Vm.RegionalFormat.Should().Be(AppCulture.Italian);
        s.Vm.DailyResetTime.Should().Be("04:00");
        s.Vm.RestartNeeded.Should().BeFalse("è quello con cui l'app è partita");
        s.Settings.SetCount.Should().Be(0);
        s.Events.Published.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_language_is_saved_and_announces_the_restart_until_the_running_one_is_back()
    {
        var s = await CreateAsync();
        var raised = new List<string?>();
        s.Vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        s.Vm.UiLanguage = AppCulture.English;
        await s.Vm.PendingWrite;
        s.Settings.Store["ui.language"].Should().Be("English");
        s.Vm.RestartNeeded.Should().BeTrue();
        raised.Should().Contain(nameof(GeneralSettingsViewModel.RestartNeeded));

        s.Vm.UiLanguage = AppCulture.System;
        await s.Vm.PendingWrite;
        s.Settings.Store["ui.language"].Should().Be("System");
        s.Vm.RestartNeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Choosing_by_name_what_the_system_already_speaks_needs_no_restart()
    {
        var s = await CreateAsync(system: Italian);

        s.Vm.UiLanguage = AppCulture.Italian;
        s.Vm.RegionalFormat = AppCulture.Italian;
        await s.Vm.PendingWrite;

        s.Vm.RestartNeeded.Should().BeFalse("al prossimo avvio non cambierebbe niente");
    }

    [Fact]
    public async Task Another_format_announces_the_restart_too()
    {
        var s = await CreateAsync();

        s.Vm.RegionalFormat = AppCulture.English;
        await s.Vm.PendingWrite;

        s.Settings.Store["ui.format"].Should().Be("English");
        s.Vm.RestartNeeded.Should().BeTrue();
    }

    [Fact]
    public async Task The_preview_of_System_is_the_system_format_even_while_another_one_is_running()
    {
        // L'app gira in inglese per scelta, il computer è italiano: "Come il sistema" deve mostrare 2,5 e non 2.5.
        var s = await CreateAsync(system: Italian, clock: new FakeClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero)),
            saved: [("ui.format", "English")]);
        s.Vm.FormatPreview.Should().Contain("12/22/2026").And.Contain("2.5");

        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = English;   // come la lascia CultureSetup all'avvio
            s.Vm.RegionalFormat = AppCulture.System;
            s.Vm.FormatPreview.Should().Contain("22/12/2026").And.Contain("2,5");
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public async Task The_preview_shows_today_where_the_person_is()
    {
        var auckland = TimeZoneInfo.CreateCustomTimeZone("test+13", TimeSpan.FromHours(13), "test+13", "test+13");
        var s = await CreateAsync(clock: new FakeClock(new DateTimeOffset(2026, 12, 22, 20, 0, 0, TimeSpan.Zero), auckland));

        s.Vm.FormatPreview.Should().Contain("23/12/2026");
    }

    [Theory]
    [InlineData("4:30", "04:30")]
    [InlineData("04.30", "04:30")]   // in Italia si scrive anche col punto
    [InlineData(" 4 ", "04:00")]
    [InlineData("23:59", "23:59")]
    public async Task The_start_of_the_day_is_read_the_way_people_write_it(string typed, string saved)
    {
        var s = await CreateAsync();

        s.Vm.DailyResetTime = typed;
        await s.Vm.PendingWrite;

        s.Settings.Store["daily_reset_time"].Should().Be(saved);
        s.Vm.DailyResetTime.Should().Be(saved, "il campo mostra l'ora capita");
        s.Vm.HasError.Should().BeFalse();
    }

    /// <summary>«00:00» qui e «12:00 AM» nella testa del gruppo erano la stessa ora. Il valore salvato resta quello di sempre.</summary>
    [Fact]
    public async Task The_start_of_the_day_is_written_as_in_the_country_and_saved_the_same()
    {
        using var _ = new CultureScope("en-US");
        var s = await CreateAsync(saved: [("daily_reset_time", "00:00")]);
        s.Vm.DailyResetTime.Replace('\u202f', ' ').Should().Be("12:00 AM");

        s.Vm.DailyResetTime = "5:30 am";
        await s.Vm.PendingWrite;
        s.Vm.DailyResetTime.Replace('\u202f', ' ').Should().Be("5:30 AM");
        s.Settings.Store["daily_reset_time"].Should().Be("05:30");
        s.Events.Published.Should().ContainSingle().Which.Should().Be(new AppDayStartChangedPayload("05:30"));

        s.Vm.DailyResetTime = "presto";
        s.Vm.DayStartError!.Replace('\u202f', ' ').Should().Be("Write a time, for example 4:30 AM.");
    }

    [Theory]
    [InlineData("25:00")]
    [InlineData("12:61")]
    [InlineData("presto")]
    [InlineData("")]
    public async Task An_impossible_hour_is_not_saved_and_the_row_says_so(string typed)
    {
        var s = await CreateAsync(saved: [("daily_reset_time", "04:00")]);

        s.Vm.DailyResetTime = typed;
        await s.Vm.PendingWrite;

        s.Vm.HasError.Should().BeTrue();
        s.Settings.Store["daily_reset_time"].Should().Be("04:00");
        s.Settings.SetCount.Should().Be(0);
        s.Events.Published.Should().BeEmpty();

        s.Vm.DailyResetTime = "05:00";
        s.Vm.HasError.Should().BeFalse();
    }

    /// <summary>Un database occupato per un attimo: prima, da lì in poi la pagina non salvava più niente e non lo diceva.</summary>
    [Fact]
    public async Task A_choice_that_could_not_be_saved_is_said_and_does_not_block_the_next_ones()
    {
        var s = await CreateAsync();
        s.Settings.ThrowOnSet = new InvalidOperationException("database is locked");
        s.Vm.DailyResetTime = "5:00";
        await s.Vm.PendingWrite;
        s.Vm.SaveFailed.Should().BeTrue();
        s.Events.Published.Should().BeEmpty("le schermate aperte non cambiano giorno per un'ora che non è stata salvata");

        s.Settings.ThrowOnSet = null;
        s.Vm.DailyResetTime = "5";   // la stessa ora, riscritta per riprovare
        await s.Vm.PendingWrite;
        s.Vm.SaveFailed.Should().BeFalse();
        s.Settings.Store["daily_reset_time"].Should().Be("05:00");

        s.Vm.UiLanguage = AppCulture.English;
        await s.Vm.PendingWrite;
        s.Settings.Store["ui.language"].Should().Be("English");
        s.Vm.RestartNeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Changing_your_mind_quickly_keeps_the_last_hour()
    {
        var s = await CreateAsync(saved: [("daily_reset_time", "04:00")]);

        s.Vm.DailyResetTime = "05:00";
        s.Vm.DailyResetTime = "04:00";
        await s.Vm.PendingWrite;

        s.Settings.Store["daily_reset_time"].Should().Be("04:00");
    }

    [Fact]
    public async Task A_new_start_of_the_day_is_announced_once_to_the_open_screens()
    {
        var s = await CreateAsync(saved: [("daily_reset_time", "00:00")]);

        s.Vm.DailyResetTime = "4:00";
        await s.Vm.PendingWrite;

        s.Events.Published.Should().ContainSingle().Which.Should().Be(new AppDayStartChangedPayload("04:00"));
    }
}
