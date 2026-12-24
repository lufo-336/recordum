using FluentAssertions;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

public class BackupDialogViewModelTests
{
    [Fact]
    public async Task RunCommand_calls_backup_service_with_chosen_path_and_passphrase()
    {
        var backup = new FakeBackupService();
        var dlg = new FakeBackupSaveFileDialog { Result = "C:/tmp/x.recbak" };
        var vm = new BackupDialogViewModel(backup, dlg, new FakeClock());

        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "passphrase-1234567890";
        vm.ConfirmPassphrase = "passphrase-1234567890";

        await vm.RunCommand.ExecuteAsync(null);

        backup.Calls.Should().ContainSingle()
            .Which.Should().Be(("C:/tmp/x.recbak", "passphrase-1234567890", BackupKind.Manual));
        vm.SuccessPath.Should().Be("C:/tmp/x.recbak");
    }

    [Fact]
    public void Browse_derives_the_default_filename_from_the_injected_clock_not_DateTime_UtcNow()
    {
        // CR20: the backup filename timestamp must come from IClock, not DateTime.UtcNow directly.
        var dlg = new FakeBackupSaveFileDialog { Result = "C:/tmp/x.recbak" };
        var clock = new FakeClock(new DateTimeOffset(2026, 3, 4, 5, 6, 0, TimeSpan.Zero));
        var vm = new BackupDialogViewModel(new FakeBackupService(), dlg, clock);

        vm.BrowseCommand.Execute(null);

        dlg.LastSuggestedName.Should().Be("recordum-20260304-0506.recbak");
    }

    [Fact]
    public void Browse_suggests_a_filename_in_local_time_not_UTC()
    {
        // TEL5-27: alle 14:00 locali (UTC+1) il nome proposto diceva 1300.
        var plusOne = TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");
        var dlg = new FakeBackupSaveFileDialog { Result = "C:/tmp/x.recbak" };
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 15, 13, 0, 0, TimeSpan.Zero), plusOne);
        var vm = new BackupDialogViewModel(new FakeBackupService(), dlg, clock);

        vm.BrowseCommand.Execute(null);

        dlg.LastSuggestedName.Should().Be("recordum-20261215-1400.recbak");
    }

    [Fact]
    public void RunCommand_disabled_when_passphrases_do_not_match()
    {
        var vm = new BackupDialogViewModel(new FakeBackupService(), new FakeBackupSaveFileDialog(), new FakeClock());
        vm.Destination = "x.recbak";
        vm.Passphrase = "a-passphrase-long";
        vm.ConfirmPassphrase = "different-passphrase";

        vm.RunCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("undici-cara", false)]
    [InlineData("dodici-carat", true)]
    [InlineData("a-long-and-strong-passphrase", true)]
    public void The_hint_and_the_button_agree(string passphrase, bool enough)
    {
        // Prima a 8–11 caratteri diceva «Sufficiente» col pulsante spento: chi scrive non capiva perché.
        var vm = new BackupDialogViewModel(new FakeBackupService(), new FakeBackupSaveFileDialog(), new FakeClock())
        {
            Destination = Whole("x.recbak"), Passphrase = passphrase, ConfirmPassphrase = passphrase,
        };

        vm.RunCommand.CanExecute(null).Should().Be(enough);
        if (passphrase.Length == 0) vm.PassphraseHint.Should().BeEmpty();
        else if (!enough) vm.PassphraseHint.Should().Contain(passphrase.Length.ToString(System.Globalization.CultureInfo.CurrentCulture)).And.Contain("12");
        else vm.PassphraseHint.Should().BeOneOf(Strings.Passphrase_Ok, Strings.Passphrase_Strong);

        vm.ConfirmPassphrase = passphrase + "?";
        vm.RunCommand.CanExecute(null).Should().BeFalse();
        if (enough) vm.PassphraseHint.Should().Be(Strings.Passphrase_Mismatch);
    }

    private static string Whole(string name) => Path.Combine(Path.GetTempPath(), "recordum-" + Guid.NewGuid().ToString("N"), name);

    private static BackupDialogViewModel TypedVm(FakeBackupService backup, string destination, FakeBackupSaveFileDialog? dlg = null) =>
        new(backup, dlg ?? new FakeBackupSaveFileDialog(), new FakeClock())
        {
            Destination = destination, Passphrase = "passphrase-1234567890", ConfirmPassphrase = "passphrase-1234567890",
        };

    [Fact]
    public async Task A_file_already_there_is_not_overwritten_unless_the_system_dialog_asked()
    {
        var dir = Directory.CreateTempSubdirectory("recordum-bk-").FullName;
        try
        {
            var file = Path.Combine(dir, "x.recbak");
            await File.WriteAllTextAsync(file, "il backup di ieri");
            var backup = new FakeBackupService();
            var vm = TypedVm(backup, file, new FakeBackupSaveFileDialog { Result = file });

            await vm.RunCommand.ExecuteAsync(null);

            backup.Calls.Should().BeEmpty("scritto a mano, nessuno ha chiesto «sostituire?»");
            vm.DestinationError.Should().Be(Strings.Backup_Create_Exists);
            vm.SuccessPath.Should().BeNull();

            vm.BrowseCommand.Execute(null);
            vm.DestinationError.Should().BeNull();
            await vm.RunCommand.ExecuteAsync(null);
            backup.Calls.Should().ContainSingle("la finestra di sistema l'ha già chiesto");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task A_destination_written_by_hand_needs_its_whole_path()
    {
        var backup = new FakeBackupService();
        var vm = TypedVm(backup, "backup.recbak");

        await vm.RunCommand.ExecuteAsync(null);

        backup.Calls.Should().BeEmpty("finirebbe nella cartella da cui è partita l'app");
        vm.DestinationError.Should().Be(Strings.Backup_Create_Path_Error);
        vm.Destination = Whole("backup.recbak");
        vm.DestinationError.Should().BeNull("lo sta correggendo");
    }

    [Fact]
    public async Task A_name_without_the_extension_gets_it()
    {
        // Senza .recbak la finestra che apre i backup non lo mostrerebbe.
        var backup = new FakeBackupService();
        var destination = Whole("prima delle ferie");

        await TypedVm(backup, $" {destination} ").RunCommand.ExecuteAsync(null);

        backup.Calls.Should().ContainSingle().Which.Path.Should().Be(destination + ".recbak");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_folder_that_is_not_there_or_not_ours_is_explained_in_plain_words(bool missing)
    {
        var backup = new FakeBackupService { Throws = missing ? new DirectoryNotFoundException("Could not find a part of the path") : new UnauthorizedAccessException("Access to the path is denied") };
        var vm = TypedVm(backup, Whole("x.recbak"));

        await vm.RunCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(Strings.Backup_Errors_DestinationNotWritable);
    }

    // Task 9 (telefono): il documento scelto col selettore di Android non è un percorso. Il backup si scrive nella copia
    // del bersaglio, poi si consegna; lo storico e il messaggio dicono dove l'utente l'ha messo.
    private sealed class DeferredTarget
    {
        public List<string> Log { get; } = [];
        public Exception? CommitThrows { get; init; }
        public BackupSaveTarget Target => new("/data/tmp/recordum-save-1.recbak", "recordum-20260304-0506.recbak",
            _ =>
            {
                Log.Add("commit");
                return CommitThrows is { } ex ? Task.FromException(ex) : Task.CompletedTask;
            },
            () => Log.Add("discard"));
    }

    private static BackupDialogViewModel ReadyVm(FakeBackupService backup, FakeBackupSaveFileDialog dlg)
    {
        var vm = new BackupDialogViewModel(backup, dlg, new FakeClock());
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "passphrase-1234567890";
        vm.ConfirmPassphrase = "passphrase-1234567890";
        return vm;
    }

    [Fact]
    public async Task A_deferred_target_is_written_at_its_path_then_committed_and_shown_by_its_display_location()
    {
        var backup = new FakeBackupService();
        var target = new DeferredTarget();
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        vm.Destination.Should().Be("recordum-20260304-0506.recbak", "il campo mostra dove andrà il file, non la copia");
        await vm.RunCommand.ExecuteAsync(null);

        backup.Calls.Should().ContainSingle().Which.Path.Should().Be("/data/tmp/recordum-save-1.recbak");
        backup.LastOptions!.LoggedPath.Should().Be("recordum-20260304-0506.recbak", "lo storico dice dove sta il file");
        target.Log.Should().Equal("commit", "discard");
        vm.SuccessPath.Should().Be("recordum-20260304-0506.recbak");
        vm.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public async Task A_local_target_logs_no_alternative_path()
    {
        var backup = new FakeBackupService();
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Result = "C:/tmp/x.recbak" });

        await vm.RunCommand.ExecuteAsync(null);

        backup.LastOptions!.LoggedPath.Should().BeNull();
        backup.LastOptions.DeliverAsync.Should().BeNull("il file è già dove deve stare: con una consegna, un guasto lo cancellerebbe");
    }

    [Fact]
    public async Task Typing_another_destination_after_browsing_drops_the_target()
    {
        var backup = new FakeBackupService();
        var target = new DeferredTarget();
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        var elsewhere = Whole("y.recbak");
        vm.Destination = elsewhere;
        target.Log.Should().Equal("discard");
        await vm.RunCommand.ExecuteAsync(null);

        backup.Calls.Should().ContainSingle().Which.Path.Should().Be(elsewhere);
        target.Log.Should().Equal(["discard"], "il bersaglio abbandonato non si consegna");
        vm.SuccessPath.Should().Be(elsewhere);
    }

    [Fact]
    public async Task A_failed_delivery_is_an_error_not_a_success_and_the_copy_is_discarded()
    {
        var backup = new FakeBackupService();
        var target = new DeferredTarget { CommitThrows = new IOException("drive offline") };
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        await vm.RunCommand.ExecuteAsync(null);

        vm.SuccessPath.Should().BeNull();
        vm.ErrorMessage.Should().Contain("drive offline");
        target.Log.Should().Equal("commit", "discard");
    }

    [Fact]
    public async Task A_failed_backup_discards_the_copy_without_delivering()
    {
        var backup = new FakeBackupService { Throws = new InvalidOperationException("boom") };
        var target = new DeferredTarget();
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        await vm.RunCommand.ExecuteAsync(null);

        vm.SuccessPath.Should().BeNull();
        target.Log.Should().Equal("discard");
    }

    [Fact]
    public void Browsing_again_discards_the_previous_copy()
    {
        var first = new DeferredTarget();
        var dlg = new FakeBackupSaveFileDialog { Target = first.Target };
        var vm = new BackupDialogViewModel(new FakeBackupService(), dlg, new FakeClock());
        vm.BrowseCommand.Execute(null);

        dlg.Target = new DeferredTarget().Target;
        vm.BrowseCommand.Execute(null);

        first.Log.Should().Equal("discard");
    }
    [Fact]
    public async Task After_a_failed_run_a_document_must_be_chosen_again()
    {
        // Review Task 9: lo scarto chiude il documento scelto; un secondo "Crea" non può riusarlo, quindi si sceglie di nuovo.
        var backup = new FakeBackupService();
        var target = new DeferredTarget { CommitThrows = new IOException("drive offline") };
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        await vm.RunCommand.ExecuteAsync(null);

        vm.Destination.Should().BeEmpty();
        vm.RunCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task After_a_failed_run_a_local_path_stays_for_a_retry()
    {
        // Il parametro muto: sul computer il percorso resta e un secondo "Crea" riscrive lì.
        var backup = new FakeBackupService { Throws = new InvalidOperationException("boom") };
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Result = "C:/tmp/x.recbak" });

        await vm.RunCommand.ExecuteAsync(null);
        backup.Throws = null;
        await vm.RunCommand.ExecuteAsync(null);

        vm.Destination.Should().Be("C:/tmp/x.recbak");
        backup.Calls.Select(c => c.Path).Should().Equal("C:/tmp/x.recbak", "C:/tmp/x.recbak");
        vm.SuccessPath.Should().Be("C:/tmp/x.recbak");
    }

    [Fact]
    public void Closing_the_page_without_running_discards_the_chosen_copy()
    {
        var target = new DeferredTarget();
        var vm = new BackupDialogViewModel(new FakeBackupService(), new FakeBackupSaveFileDialog { Target = target.Target }, new FakeClock());
        vm.BrowseCommand.Execute(null);

        ((IDisposable)vm).Dispose();

        target.Log.Should().Equal("discard");
    }

    private sealed class BlockingBackupService(TaskCompletionSource entered, TaskCompletionSource gate) : IBackupService
    {
        public async Task<BackupResult> CreateAsync(string destinationPath, string passphrase, BackupOptions options, CancellationToken ct = default)
        {
            entered.TrySetResult();
            await gate.Task.WaitAsync(ct);
            return new BackupResult(
                Guid.NewGuid(),
                destinationPath,
                1,
                new BackupManifest("2.7", "3.10.0", DateTime.UtcNow, options.Kind, 1,
                    new BackupCounts(0, 0, 0, 0),
                    Array.Empty<PluginManifestSnapshot>(),
                    new PermissionState(new Dictionary<string, IReadOnlyList<string>>())));
        }
    }

    [Fact]
    public async Task BrowseCommand_is_disabled_and_ignored_while_backup_is_running()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dlg = new FakeBackupSaveFileDialog { Result = "C:/tmp/other.recbak" };
        var first = Whole("first.recbak");
        var vm = new BackupDialogViewModel(new BlockingBackupService(entered, gate), dlg, new FakeClock())
        {
            Destination = first,
            Passphrase = "passphrase-1234567890",
            ConfirmPassphrase = "passphrase-1234567890",
        };

        vm.BrowseCommand.CanExecute(null).Should().BeTrue();
        var run = vm.RunCommand.ExecuteAsync(null);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsRunning.Should().BeTrue();
        vm.BrowseCommand.CanExecute(null).Should().BeFalse();
        await vm.BrowseCommand.ExecuteAsync(null);
        dlg.LastSuggestedName.Should().BeNull("ExecuteAsync non consulta CanExecute: serve la guardia nel metodo");
        vm.Destination.Should().Be(first);

        gate.SetResult();
        await run;
        vm.BrowseCommand.CanExecute(null).Should().BeTrue();
    }
}
