using FluentAssertions;
using Recordum.Core.Backup;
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
    public void RunCommand_disabled_when_passphrases_do_not_match()
    {
        var vm = new BackupDialogViewModel(new FakeBackupService(), new FakeBackupSaveFileDialog(), new FakeClock());
        vm.Destination = "x.recbak";
        vm.Passphrase = "a-passphrase-long";
        vm.ConfirmPassphrase = "different-passphrase";

        vm.RunCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("short", PassphraseStrength.Weak)]
    [InlineData("medium-pp", PassphraseStrength.Ok)]
    [InlineData("a-long-and-strong-passphrase", PassphraseStrength.Strong)]
    public void Strength_classifies_by_length(string pass, PassphraseStrength expected)
    {
        var vm = new BackupDialogViewModel(new FakeBackupService(), new FakeBackupSaveFileDialog(), new FakeClock());
        vm.Passphrase = pass;
        vm.Strength.Should().Be(expected);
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
    }

    [Fact]
    public async Task Typing_another_destination_after_browsing_drops_the_target()
    {
        var backup = new FakeBackupService();
        var target = new DeferredTarget();
        var vm = ReadyVm(backup, new FakeBackupSaveFileDialog { Target = target.Target });

        vm.Destination = "C:/elsewhere/y.recbak";
        target.Log.Should().Equal("discard");
        await vm.RunCommand.ExecuteAsync(null);

        backup.Calls.Should().ContainSingle().Which.Path.Should().Be("C:/elsewhere/y.recbak");
        target.Log.Should().Equal(["discard"], "il bersaglio abbandonato non si consegna");
        vm.SuccessPath.Should().Be("C:/elsewhere/y.recbak");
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
}
