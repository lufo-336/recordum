using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

[Collection(ProcessGlobalCultureCollection.Name)]
public class BackupHistoryViewModelTests
{
    private static BackupLog Row(string path, DateTime? createdAt = null) => new()
    {
        Id = Guid.NewGuid(), CreatedAt = createdAt ?? DateTime.UtcNow, Kind = "Manual", Path = path, SizeBytes = 10, SchemaVersion = "2.21", AppVersion = "1.0.0",
    };

    private static async Task<(BackupHistoryViewModel Vm, FakeBackupLogService Log, FakeConfirmationDialog Confirm, FakeFolderOpener Opener)> LoadedAsync(params string[] paths)
    {
        var log = new FakeBackupLogService();
        foreach (var path in paths) log.Rows.Add(Row(path));
        var confirm = new FakeConfirmationDialog();
        var opener = new FakeFolderOpener();
        var vm = new BackupHistoryViewModel(log, opener, new FakeClock(), confirm);
        await vm.LoadAsync();
        return (vm, log, confirm, opener);
    }

    private static string NewFile(out string dir)
    {
        dir = Directory.CreateTempSubdirectory("recordum-history-").FullName;
        var file = Path.Combine(dir, "recordum-20261215-1400.recbak");
        File.WriteAllText(file, "x");
        return file;
    }

    [Fact]
    public async Task LoadAsync_populates_rows()
    {
        var s = await LoadedAsync("/x");
        s.Vm.Rows.Should().ContainSingle().Which.Kind.Should().Be("Manual");
    }

    private sealed class WhileAsking(Func<Task> meanwhile) : IConfirmationDialog
    {
        public async Task<bool> ConfirmAsync(string title, string message, string confirmLabel) { await meanwhile(); return true; }
    }

    [Fact]
    public async Task A_row_deleted_while_the_list_was_being_read_again_goes_away_all_the_same()
    {
        // La pagina ora si rilegge da sola quando parte un backup: può succedere con la domanda «Elimina?» aperta.
        var log = new FakeBackupLogService();
        log.Rows.Add(Row("document.recbak"));
        BackupHistoryViewModel vm = null!;
        vm = new BackupHistoryViewModel(log, new FakeFolderOpener(), new FakeClock(), new WhileAsking(() => vm.LoadAsync()));
        await vm.LoadAsync();

        await vm.DeleteCommand.ExecuteAsync(vm.Rows[0]);

        log.Deleted.Should().ContainSingle();
        vm.Rows.Should().BeEmpty();
    }

    /// <summary>Ogni lettura aspetta il suo turno, nell'ordine in cui è partita.</summary>
    private sealed class SlowLog(params TaskCompletionSource[] gates) : IBackupLogService
    {
        private int _reads;
        public Task RecordAsync(BackupLog row, CancellationToken ct = default) => throw new NotSupportedException();
        public async Task<IReadOnlyList<BackupLog>> ListAsync(int take = 50, CancellationToken ct = default) { await gates[_reads++].Task; return [Row("/x")]; }
        public Task<BackupLog?> GetAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task DeleteAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Two_reads_at_once_do_not_show_every_backup_twice()
    {
        // Finiscono una dopo l'altra, come sul thread dell'interfaccia: liberate insieme, qui le due riprese girano in parallelo.
        var (one, two) = (new TaskCompletionSource(), new TaskCompletionSource());
        var vm = new BackupHistoryViewModel(new SlowLog(one, two), new FakeFolderOpener(), new FakeClock(), new FakeConfirmationDialog());
        var (first, second) = (vm.LoadAsync(), vm.LoadAsync());
        one.SetResult();
        await first;
        two.SetResult();
        await second;
        vm.Rows.Should().ContainSingle();
    }

    [Theory]
    [InlineData("it-IT", "15/12/2026 14:00")]
    [InlineData("en-GB", "15/12/2026 14:00")]
    [InlineData("de-DE", "15.12.2026 14:00")]
    public async Task The_date_is_local_and_written_the_way_the_user_reads_dates(string culture, string shown)
    {
        // TEL5-27: un backup delle 14:00 locali (UTC+1) compariva in cronologia come 13:00.
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var plusOne = TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");
            var log = new FakeBackupLogService();
            log.Rows.Add(Row("/x", new DateTime(2026, 12, 15, 13, 0, 0, DateTimeKind.Utc)));
            var vm = new BackupHistoryViewModel(log, new FakeFolderOpener(), new FakeClock(localTimeZone: plusOne), new FakeConfirmationDialog());

            await vm.LoadAsync();

            vm.Rows[0].CreatedAtDisplay.Should().Be(shown);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public async Task Deleting_asks_first_and_says_which_file()
    {
        var file = NewFile(out var dir);
        try
        {
            var s = await LoadedAsync(file);
            s.Confirm.Result = false;

            await s.Vm.DeleteCommand.ExecuteAsync(s.Vm.Rows[0]);

            s.Confirm.LastTitle.Should().Be(Strings.Backup_History_Delete_Title);
            s.Confirm.LastMessage.Should().StartWith("recordum-20261215-1400.recbak ");
            s.Confirm.LastConfirmLabel.Should().Be(Strings.Backup_History_Delete);
            File.Exists(file).Should().BeTrue("ha detto di no");
            s.Vm.Rows.Should().ContainSingle();
            s.Log.Deleted.Should().BeEmpty();

            s.Confirm.Result = true;
            await s.Vm.DeleteCommand.ExecuteAsync(s.Vm.Rows[0]);

            File.Exists(file).Should().BeFalse();
            s.Vm.Rows.Should().BeEmpty();
            s.Log.Deleted.Should().ContainSingle();
            s.Vm.Message.Should().BeNull();
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task A_file_that_cannot_be_deleted_keeps_its_row_and_says_so()
    {
        // Prima la riga spariva lo stesso: il file restava sul disco, e l'app non lo mostrava più.
        var dir = Directory.CreateTempSubdirectory("recordum-history-").FullName;
        try
        {
            var stuck = Path.Combine(dir, "a.recbak");
            var s = await LoadedAsync(stuck);
            // Un file tenuto aperto da qualcun altro (Windows) o in una cartella di sola lettura (Unix) non si cancella.
            File.WriteAllText(stuck, "x");
            using var held = OperatingSystem.IsWindows() ? new FileStream(stuck, FileMode.Open, FileAccess.Read, FileShare.None) : null;
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);

            await s.Vm.DeleteCommand.ExecuteAsync(s.Vm.Rows[0]);

            s.Vm.Rows.Should().ContainSingle();
            s.Log.Deleted.Should().BeEmpty();
            s.Vm.Message.Should().Be(Strings.Backup_History_Delete_Failed);
        }
        finally
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task The_question_says_when_only_the_line_goes_away()
    {
        // Sul telefono lo storico porta il nome del documento scelto, non un percorso: il file non si può toccare.
        var gone = Path.Combine(Path.GetTempPath(), "recordum-gone-" + Guid.NewGuid().ToString("N"), "a.recbak");
        var s = await LoadedAsync("recordum-20261215-1400.recbak", gone);

        await s.Vm.DeleteCommand.ExecuteAsync(s.Vm.Rows.Single(r => r.Path == gone));
        s.Confirm.LastMessage.Should().Be(Strings.Backup_History_Delete_Missing);
        await s.Vm.DeleteCommand.ExecuteAsync(s.Vm.Rows[0]);
        s.Confirm.LastMessage.Should().Be(Strings.Backup_History_Delete_RowOnly);

        s.Vm.Rows.Should().BeEmpty();
        s.Log.Deleted.Should().HaveCount(2);
    }

    [Fact]
    public async Task OpenFolderCommand_opens_the_folder_that_holds_the_backup()
    {
        var file = NewFile(out var dir);
        try
        {
            var s = await LoadedAsync(file);
            await s.Vm.OpenFolderCommand.ExecuteAsync(s.Vm.Rows[0]);
            s.Opener.Opened.Should().ContainSingle().Which.Should().Be(dir);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task When_the_folder_is_gone_opening_it_says_so()
    {
        var s = await LoadedAsync(Path.Combine(Path.GetTempPath(), "recordum-gone-" + Guid.NewGuid().ToString("N"), "a.recbak"));

        await s.Vm.OpenFolderCommand.ExecuteAsync(s.Vm.Rows[0]);

        s.Opener.Opened.Should().BeEmpty();
        s.Vm.Message.Should().Be(Strings.Backup_History_FolderGone, "un pulsante che non fa niente sembra rotto");
    }
}
