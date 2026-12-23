using System.Globalization;
using FluentAssertions;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

public class DataAndBackupPageViewModelTests
{
    private sealed record Sut(DataAndBackupPageViewModel Page, FakeBackupDialogLauncher Launcher, FakeBackupLogService Log, FakeExportDialogLauncher Export)
    {
        public void ABackupAppears(string kind = "Manual") => Log.Rows.Add(new BackupLog
        {
            Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow, Kind = kind, Path = "/x", SizeBytes = 1, SchemaVersion = "2.21", AppVersion = "1.0.0",
        });
    }

    private static async Task<Sut> LoadedAsync(bool restored = false)
    {
        var settings = new FakeAppSettingService { Store = { ["backup.auto.enabled"] = "true" } };
        var launcher = new FakeBackupDialogLauncher { Restored = restored };
        var log = new FakeBackupLogService();
        var export = new FakeExportDialogLauncher();
        var page = new DataAndBackupPageViewModel(
            new BackupSettingsViewModel(settings, new FakeAutoBackupKeyStore { Has = true }, new FakeBackupSchedulerRunner(),
                new FakeFolderPicker(), new FakeAutoBackupDocuments(), new FakeBackupStoragePaths(), launcher),
            new BackupHistoryViewModel(log, new FakeFolderOpener(), new FakeClock(), new FakeConfirmationDialog()), launcher, export);
        await page.LoadAsync();
        return new Sut(page, launcher, log, export);
    }

    [Fact]
    public async Task A_finished_backup_says_where_it_went_and_joins_the_history()
    {
        var s = await LoadedAsync();
        s.Launcher.SavedTo = "/home/me/recordum.recbak";
        s.ABackupAppears();

        await s.Page.BackupNowCommand.ExecuteAsync(null);

        s.Launcher.BackupShown.Should().Be(1);
        s.Page.SavedMessage.Should().Be(string.Format(CultureInfo.CurrentCulture, Strings.Backup_Create_Success, "/home/me/recordum.recbak"));
        s.Page.History.Rows.Should().ContainSingle();

        s.Launcher.SavedTo = null;
        await s.Page.BackupNowCommand.ExecuteAsync(null);
        s.Page.SavedMessage.Should().BeNull("questa volta ha annullato: quello di prima non c'entra");
    }

    [Fact]
    public async Task Trying_the_automatic_backup_updates_the_history_too()
    {
        var s = await LoadedAsync();
        s.ABackupAppears("Auto");

        await s.Page.TryNowCommand.ExecuteAsync(null);

        s.Page.Settings.TryResult.Should().Be(Strings.Backup_Settings_TestCreated, "dice di guardare nella cronologia: dev'esserci");
        s.Page.History.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task Everything_can_be_exported_from_here_where_exporting_exists()
    {
        var s = await LoadedAsync();
        s.Page.CanExport.Should().BeTrue();
        await s.Page.ExportAllCommand.ExecuteAsync(null);
        s.Export.LibraryCount.Should().Be(1);

        s.Export.IsAvailable = false;
        s.Page.CanExport.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Restore_reloads_the_history_only_when_the_database_was_not_replaced(bool restored, int rowsAfter)
    {
        // F2c-2: dopo un restore riuscito il database resta chiuso fino all'uscita; rileggere lo storico aspetterebbe
        // per sempre (era il blocco della suite UI su Linux in CI 39299317717).
        var s = await LoadedAsync(restored);
        s.ABackupAppears("PreRestore");

        await s.Page.RestoreCommand.ExecuteAsync(null);

        s.Launcher.RestoreShown.Should().Be(1);
        s.Page.History.Rows.Should().HaveCount(rowsAfter);
    }
}
