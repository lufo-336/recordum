using FluentAssertions;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

public class DataAndBackupPageViewModelTests
{
    private static (DataAndBackupPageViewModel Page, FakeAutoBackupKeyStore Keys, FakeBackupDialogLauncher Launcher, FakeAppSettingService Settings) Build(
        bool autoBackupKey = false, bool enabled = false)
    {
        var settings = new FakeAppSettingService();
        settings.Store["backup.auto.enabled"] = enabled ? "true" : "false";
        var keys = new FakeAutoBackupKeyStore { Has = autoBackupKey };
        var launcher = new FakeBackupDialogLauncher();
        var page = new DataAndBackupPageViewModel(
            new BackupSettingsViewModel(settings, keys, new FakeBackupSchedulerRunner(), new FakeFolderPicker(), new FakeBackupStoragePaths()),
            new BackupHistoryViewModel(new FakeBackupLogService(), new FakeFolderOpener(), new FakeClock()), launcher);
        return (page, keys, launcher, settings);
    }

    [Fact]
    public async Task The_two_commands_open_their_dialogs()
    {
        var b = Build();
        await b.Page.LoadAsync();
        await b.Page.BackupNowCommand.ExecuteAsync(null);
        await b.Page.RestoreCommand.ExecuteAsync(null);
        (b.Launcher.BackupShown, b.Launcher.RestoreShown).Should().Be((1, 1));
    }

    [Fact]
    public async Task AutoBackupOffWarning_shows_when_enabled_without_a_readable_passphrase_and_not_with_one()
    {
        var without = Build(enabled: true, autoBackupKey: false);
        await without.Page.LoadAsync();
        without.Page.AutoBackupOffWarning.Should().BeTrue();

        var with = Build(enabled: true, autoBackupKey: true);
        await with.Page.LoadAsync();
        with.Page.AutoBackupOffWarning.Should().BeFalse();
    }

    [Fact]
    public async Task Self_disabled_by_the_scheduler_shows_its_own_warning_and_re_enabling_with_a_passphrase_clears_it()
    {
        var b = Build(enabled: false, autoBackupKey: false);
        b.Settings.Store["backup.auto.disabled_reason"] = "no_passphrase";
        await b.Page.LoadAsync();
        b.Page.AutoBackupOffWarning.Should().BeTrue("acceso in passato, ora spento: l'utente non e' stato lui");
        b.Page.AutoBackupOffText.Should().Be(Recordum.Presentation.Resources.Strings.Backup_Settings_SelfDisabledWarning);

        b.Page.Settings.IsEnabled = true;
        b.Page.Settings.NewPassphrase = b.Page.Settings.ConfirmPassphrase = "passphrase-1234567890";
        await b.Page.Settings.SaveCommand.ExecuteAsync(null);

        b.Settings.Store["backup.auto.disabled_reason"].Should().BeEmpty();
        b.Page.AutoBackupOffWarning.Should().BeFalse();
    }

    [Fact]
    public async Task Without_the_signal_a_user_choice_to_switch_off_shows_no_warning()
    {
        var b = Build(enabled: false, autoBackupKey: false);
        await b.Page.LoadAsync();
        b.Page.AutoBackupOffWarning.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Restore_reloads_the_history_only_when_the_database_was_not_replaced(bool restored, int rowsAfter)
    {
        // F2c-2: dopo un restore riuscito il database resta chiuso fino all'uscita; rileggere lo storico aspetterebbe
        // per sempre (era il blocco della suite UI su Linux in CI 39299317717).
        var log = new FakeBackupLogService();
        var launcher = new FakeBackupDialogLauncher { Restored = restored };
        var page = new DataAndBackupPageViewModel(
            new BackupSettingsViewModel(new FakeAppSettingService(), new FakeAutoBackupKeyStore(), new FakeBackupSchedulerRunner(), new FakeFolderPicker(), new FakeBackupStoragePaths()),
            new BackupHistoryViewModel(log, new FakeFolderOpener(), new FakeClock()), launcher);
        await page.LoadAsync();
        log.Rows.Add(new Recordum.Core.Models.BackupLog { Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow, Kind = "PreRestore", Path = "/x", SizeBytes = 1, SchemaVersion = "2.19", AppVersion = "1.0.0" });

        await page.RestoreCommand.ExecuteAsync(null);

        page.History.Rows.Should().HaveCount(rowsAfter);
    }
}
