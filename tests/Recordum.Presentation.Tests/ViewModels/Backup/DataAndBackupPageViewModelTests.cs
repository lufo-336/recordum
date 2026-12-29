using System.Globalization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Data.Backup;
using Recordum.Presentation.Bootstrap;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

public class DataAndBackupPageViewModelTests
{
    private sealed class Scheduler : IBackupScheduler
    {
        public Func<BackupRunOutcome> Run { get; set; } = () => BackupRunOutcome.NotDue;
        public Task<BackupRunOutcome> RunDueAsync(CancellationToken ct = default) => Task.FromResult(Run());
        public Task<BackupRunOutcome> RunNowAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public DateTime? NextRunUtc => null;
        public bool IsEnabled => true;
    }

    private sealed record Sut(DataAndBackupPageViewModel Page, FakeBackupDialogLauncher Launcher, FakeBackupLogService Log, FakeExportDialogLauncher Export,
        FakeAppSettingService Saved, Scheduler Scheduler, BackupSchedulerHost Host)
    {
        /// <summary>Un giro parte da solo a pagina aperta, e la pagina ha finito di seguirlo.</summary>
        public async Task RunsByItselfAsync(Func<BackupRunOutcome> run)
        {
            Scheduler.Run = run;
            await Host.CheckNowAsync();
            await Page.Following;
        }

        public void ABackupAppears(string kind = "Manual") => Log.Rows.Add(new BackupLog
        {
            Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow, Kind = kind, Path = "/x", SizeBytes = 1, SchemaVersion = "2.21", AppVersion = "1.0.0",
        });
    }

    /// <param name="ui">Il thread della pagina; senza, segue i giri direttamente.</param>
    private static async Task<Sut> LoadedAsync(bool restored = false, SynchronizationContext? ui = null)
    {
        var settings = new FakeAppSettingService { Store = { ["backup.auto.enabled"] = "true" } };
        var launcher = new FakeBackupDialogLauncher { Restored = restored };
        var log = new FakeBackupLogService();
        var export = new FakeExportDialogLauncher();
        var scheduler = new Scheduler();
        var host = new BackupSchedulerHost(
            new ServiceCollection().AddScoped<IBackupScheduler>(_ => scheduler).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackupSchedulerHost>.Instance, new BackupSchedulerOptions { InitialDelay = TimeSpan.FromHours(1), Interval = TimeSpan.FromHours(1) },
            new FakeBackupStoragePaths(), new FakeClock());
        host.Initialize();
        SynchronizationContext.SetSynchronizationContext(ui);
        var page = new DataAndBackupPageViewModel(
            new BackupSettingsViewModel(settings, new FakeAutoBackupKeyStore { Has = true }, new FakeBackupSchedulerRunner(),
                new FakeFolderPicker(), new FakeAutoBackupDocuments(), new FakeBackupStoragePaths(), launcher),
            new BackupHistoryViewModel(log, new FakeFolderOpener(), new FakeClock(), new FakeConfirmationDialog()), launcher, export, host);
        SynchronizationContext.SetSynchronizationContext(null);
        await page.LoadAsync();
        return new Sut(page, launcher, log, export, settings, scheduler, host);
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
    public async Task A_backup_that_starts_by_itself_shows_on_the_open_page()
    {
        // TEL5-32: sul telefono l'app può ripartire proprio su questa pagina, ed è lì che il backup parte da solo.
        var s = await LoadedAsync();
        s.Saved.Store[BackupScheduler.LastErrorKey] = BackupScheduler.OtherError;
        await s.Page.LoadAsync();
        s.Page.Settings.Warning.Should().Be(Strings.Backup_Settings_LastFailed_Other);

        await s.RunsByItselfAsync(() =>
        {
            s.ABackupAppears("Auto");
            s.Saved.Store[BackupScheduler.LastErrorKey] = string.Empty;
            return BackupRunOutcome.Created;
        });

        s.Page.History.Rows.Should().ContainSingle();
        s.Page.Settings.Warning.Should().BeNull("quello di prima è superato");
    }

    [Fact]
    public async Task One_that_fails_by_itself_warns_on_the_open_page()
    {
        var s = await LoadedAsync();

        await s.RunsByItselfAsync(() =>
        {
            s.Saved.Store[BackupScheduler.LastErrorKey] = BackupScheduler.FolderError;
            throw new IOException("la cartella non c'è più");
        });

        s.Page.Settings.Warning.Should().Be(Strings.Backup_Settings_LastFailed_Folder);
    }

    [Fact]
    public async Task One_that_switches_itself_off_is_seen_off_on_the_open_page()
    {
        var s = await LoadedAsync();
        var written = s.Saved.SetCount;

        await s.RunsByItselfAsync(() =>
        {
            s.Saved.Store["backup.auto.enabled"] = "false";
            s.Saved.Store[BackupScheduler.DisabledReasonKey] = BackupScheduler.NoPassphrase;
            return BackupRunOutcome.SwitchedOff;
        });

        s.Page.Settings.IsEnabled.Should().BeFalse();
        s.Page.Settings.Warning.Should().Be(Strings.Backup_Settings_SelfDisabledWarning);
        await s.Page.Settings.PendingWrite;
        s.Saved.SetCount.Should().Be(written, "l'ha già scritto chi si è spento: non è una scelta dell'utente");
    }

    private sealed class WaitingLine : SynchronizationContext
    {
        private readonly List<Action> _posted = [];
        public override void Post(SendOrPostCallback d, object? state) => _posted.Add(() => d(state));
        public void Run() => _posted.ForEach(call => call());
    }

    [Fact]
    public async Task The_page_changes_only_on_its_own_thread()
    {
        var ui = new WaitingLine();
        var s = await LoadedAsync(ui: ui);

        await s.RunsByItselfAsync(() => { s.ABackupAppears("Auto"); return BackupRunOutcome.Created; });
        s.Page.History.Rows.Should().BeEmpty("il giro finisce su un altro thread, e l'elenco è a schermo");

        ui.Run();
        await s.Page.Following;
        s.Page.History.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task A_closed_page_stops_following()
    {
        var s = await LoadedAsync();
        s.Page.Dispose();

        await s.RunsByItselfAsync(() => { s.ABackupAppears("Auto"); return BackupRunOutcome.Created; });

        s.Page.History.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task A_follow_already_queued_on_the_ui_thread_does_not_run_after_the_page_is_closed()
    {
        var ui = new WaitingLine();
        var s = await LoadedAsync(ui: ui);

        await s.RunsByItselfAsync(() => { s.ABackupAppears("Auto"); return BackupRunOutcome.Created; });
        s.Page.Dispose();
        ui.Run();
        await s.Page.Following;

        s.Page.History.Rows.Should().BeEmpty("lo scope della pagina chiusa non va più toccato");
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

    [Fact]
    public async Task UndoRestore_is_offered_only_for_copies_within_thirty_days_and_prunes_older_ones()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
        var tempRoot = Path.Combine(Path.GetTempPath(), $"recordum-undo-vm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var paths = new FakeBackupStoragePaths { Root = tempRoot };
            Directory.CreateDirectory(paths.BackupsDirectory);
            var clock = new FakeClock(new DateTimeOffset(2026, 12, 24, 21, 0, 0, TimeSpan.Zero), localTimeZone: TimeZoneInfo.Utc);
            var settings = new FakeAppSettingService();
            var launcher = new FakeBackupDialogLauncher();
            var log = new FakeBackupLogService();
            var scheduler = new Scheduler();
            var host = new BackupSchedulerHost(
                new ServiceCollection().AddScoped<IBackupScheduler>(_ => scheduler).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                NullLogger<BackupSchedulerHost>.Instance,
                new BackupSchedulerOptions { InitialDelay = TimeSpan.FromHours(1), Interval = TimeSpan.FromHours(1) },
                paths, clock);
            using var page = new DataAndBackupPageViewModel(
                new BackupSettingsViewModel(settings, new FakeAutoBackupKeyStore { Has = true }, new FakeBackupSchedulerRunner(),
                    new FakeFolderPicker { IsAvailable = false }, new FakeAutoBackupDocuments { IsAvailable = true }, paths, launcher),
                new BackupHistoryViewModel(log, new FakeFolderOpener(), clock, new FakeConfirmationDialog()),
                launcher, new FakeExportDialogLauncher(), host, paths, clock);

            await page.LoadAsync();
            page.CanUndoRestore.Should().BeFalse();
            page.UndoRestoreHint.Should().BeNull();

            var expired = Path.GetFullPath(Path.Combine(paths.BackupsDirectory, "pre-restore-20261120-100000.recbak"));
            var goodOld = Path.GetFullPath(Path.Combine(paths.BackupsDirectory, "pre-restore-20261224-200500.recbak"));
            var latest = Path.GetFullPath(Path.Combine(paths.BackupsDirectory, "pre-restore-20261224-201200.recbak"));
            await File.WriteAllBytesAsync(expired, [1]);
            await File.WriteAllBytesAsync(goodOld, [2]);
            await File.WriteAllBytesAsync(latest, [3]);

            await page.LoadAsync();

            File.Exists(expired).Should().BeFalse("oltre 30 giorni viene tolta");
            page.CanUndoRestore.Should().BeTrue();
            page.UndoRestoreHint.Should().Be("I dati che avevi il 24/12/2026 alle 20:12 sono ancora su questo telefono, fino al 23/01/2027.");

            await page.UndoRestoreCommand.ExecuteAsync(null);
            launcher.UndoRestoreShown.Should().Be(1);
            launcher.LastUndoSnapshots.Select(x => x.Path).Should().Equal(latest, goodOld);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUi;
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }
}
