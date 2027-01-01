using System.Globalization;
using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

[Collection(ProcessGlobalCultureCollection.Name)]
public class RestoreDialogViewModelTests
{
    [Fact]
    public async Task PreviewCommand_populates_manifest_summary()
    {
        var restore = new FakeRestoreService();
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock());
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";

        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        vm.Manifest.Should().NotBeNull();
        vm.Manifest!.SchemaVersion.Should().Be("2.7");
        vm.Warnings.Should().BeEmpty();
        vm.IsPreviewLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task The_preview_says_when_it_was_made_and_what_is_inside()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("it-IT");
        var file = Path.Combine(Path.GetTempPath(), $"recordum-{Guid.NewGuid():N}.recbak");
        try
        {
            await File.WriteAllBytesAsync(file, new byte[3 * 1024 * 1024]);
            var plusOne = TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");
            var restore = new FakeRestoreService { CreatedAtUtc = new DateTime(2026, 12, 15, 13, 0, 0, DateTimeKind.Utc), Counts = new BackupCounts(12, 3456, 7, 1) };
            var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog(), new FakeClock(localTimeZone: plusOne)) { SourcePath = file, Passphrase = "a-passphrase-long" };
            vm.PreviewTitle.Should().BeNull();
            vm.PreviewRows.Should().BeEmpty();

            await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

            vm.PreviewTitle.Should().Be(string.Format(CultureInfo.CurrentCulture, Strings.Restore_Preview_Made, "15/12/2026 14:00"));
            vm.PreviewRows.Should().Equal(
                new RestorePreviewRow(Strings.Restore_Preview_Habits, "12"),
                new RestorePreviewRow(Strings.Restore_Preview_Records, "3.456"),
                new RestorePreviewRow(Strings.Restore_Preview_Notes, "7"),
                new RestorePreviewRow(Strings.Restore_Preview_Photos, "1"),
                new RestorePreviewRow(Strings.Restore_Preview_Size, "3,0\u00A0MB"));

            vm.Passphrase = "another-passphrase";
            vm.PreviewTitle.Should().BeNull("è un'altra passphrase: quello che si vedeva non vale più");
            vm.PreviewRows.Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_that_cannot_be_read_is_a_sentence_not_a_crash(bool preview)
    {
        // Prima un errore di lettura usciva dal comando: la finestra moriva, e con lei l'app.
        var denied = new UnauthorizedAccessException("Access to the path is denied");
        var restore = new FakeRestoreService { PreviewThrows = preview ? denied : null, RestoreThrows = preview ? null : denied };
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog(), new FakeClock()) { SourcePath = "x.recbak", Passphrase = "a-passphrase-long" };

        await vm.PreviewCommand.ExecuteAsync(null);
        if (!preview) await vm.RunCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(Strings.Restore_Errors_Unreadable);
        vm.IsCompleted.Should().BeFalse();
        vm.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Any_other_failure_of_the_restore_is_said_too()
    {
        var restore = new FakeRestoreService { RestoreThrows = new InvalidOperationException("boom") };
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog(), new FakeClock()) { SourcePath = "x.recbak", Passphrase = "a-passphrase-long" };
        await vm.PreviewCommand.ExecuteAsync(null);

        await vm.RunCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(string.Format(CultureInfo.CurrentCulture, Strings.Restore_Errors_Failed, "boom"));
        vm.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Once_restored_nothing_can_be_started_again()
    {
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog(), new FakeClock()) { SourcePath = "x.recbak", Passphrase = "a-passphrase-long" };
        vm.CanEdit.Should().BeTrue();
        await vm.PreviewCommand.ExecuteAsync(null);
        await vm.RunCommand.ExecuteAsync(null);

        vm.IsCompleted.Should().BeTrue();
        vm.CanEdit.Should().BeFalse("il database è già cambiato: resta solo da chiudere Recordum");
        (vm.BrowseCommand.CanExecute(null), vm.PreviewCommand.CanExecute(null), vm.RunCommand.CanExecute(null)).Should().Be((false, false, false));
        vm.Passphrase = "another-passphrase";
        vm.IsCompleted.Should().BeTrue("un tasto premuto dopo non può far dimenticare che i dati sono cambiati");
    }

    [Fact]
    public async Task RunCommand_disabled_until_preview_loaded()
    {
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock());
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";

        vm.RunCommand.CanExecute(null).Should().BeFalse();
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));
        vm.RunCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task RunCommand_surfaces_unavailable_plugins()
    {
        var restore = new FakeRestoreService { Unavailable = ["io.example.missing"] };
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock());
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        await vm.RunCommand.ExecuteAsync(null);

        vm.UnavailablePlugins.Should().ContainSingle().Which.Should().Be("io.example.missing");
        vm.IsCompleted.Should().BeTrue();
    }

    [Theory]
    [InlineData("busy")]
    [InlineData("swap_failed")]
    public async Task RunCommand_turns_a_busy_or_failed_swap_into_a_readable_message(string code)
    {
        var restore = new FakeRestoreService { RestoreThrows = new RestoreException(code, "raw detail") };
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock());
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        await vm.RunCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(code == "busy" ? Strings.Restore_Errors_Busy : Strings.Restore_Errors_SwapFailed);
        vm.IsCompleted.Should().BeFalse();
    }

    [Theory]
    [InlineData("damaged")]
    [InlineData("no_space")]
    [InlineData("invalid_passphrase")]
    [InlineData("trial_schema")]
    public async Task What_went_wrong_is_said_with_its_own_words(string code)
    {
        // Un file tagliato a metà non è una passphrase sbagliata: chi se lo sente dire crede di aver perso la sua.
        var restore = new FakeRestoreService { PreviewThrows = new RestoreException(code, "raw detail") };
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog(), new FakeClock()) { SourcePath = "x.recbak", Passphrase = "a-passphrase-long" };

        await vm.PreviewCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(code switch
        {
            "damaged" => Strings.Restore_Errors_Damaged,
            "no_space" => Strings.Restore_Errors_NoSpace,
            "trial_schema" => Strings.Restore_Errors_TrialSchema,
            _ => Strings.Restore_Errors_InvalidPassphrase,
        });
        vm.IsPreviewLoaded.Should().BeFalse();
    }

    [Theory]
    [InlineData(SyncJoinState.Joined, true)]
    [InlineData(SyncJoinState.NotConfigured, false)]
    public async Task RestoreConfirmationMentionsSyncWhenActive(SyncJoinState state, bool expectedMention)
    {
        var sync = new StubSyncService(state);
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock(), sync);
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";

        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsPreviewLoaded.Should().BeTrue();
        if (expectedMention)
            vm.Warnings.Should().Contain(Strings.Restore_SyncActiveNote);
        else
            vm.Warnings.Should().NotContain(Strings.Restore_SyncActiveNote);
    }

    [Fact]
    public async Task SyncServiceFailureDoesNotBreakRestorePreview()
    {
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" }, new FakeClock(), new StubSyncService(SyncJoinState.Joined, throws: true));
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";

        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsPreviewLoaded.Should().BeTrue();
        vm.ErrorMessage.Should().BeNullOrEmpty();
        vm.Warnings.Should().NotContain(Strings.Restore_SyncActiveNote);
    }

    private sealed class StubSyncService(SyncJoinState state, bool throws = false) : ISyncService
    {
        public Task<SyncRunResult> RunAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<SyncStatus> GetStatusAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SyncItemToFix>> ListItemsToFixAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AcceptRepairAsync(Guid periodId, CancellationToken ct) => throw new NotSupportedException();
        public Task SetPassphraseAsync(string passphrase, CancellationToken ct) => throw new NotSupportedException();
        public Task<SyncJoinState> GetJoinStateAsync(CancellationToken ct) => throws ? throw new InvalidOperationException("boom") : Task.FromResult(state);
        public Task JoinAsync(SyncJoinChoice choice, CancellationToken ct) => throw new NotSupportedException();
        public Task DisconnectAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task ExportPlainAsync(Stream rcsync, Stream zipOut, string passphrase, CancellationToken ct) => throw new NotSupportedException();
        public Task ReencryptAsync(Stream zipIn, Stream rcsyncOut, string passphrase, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class BlockingRestoreService(TaskCompletionSource entered, TaskCompletionSource gate) : IRestoreService
    {
        public Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default) =>
            Task.FromResult(new RestorePreview(
                new BackupManifest("2.7", "3.10.0", DateTime.UtcNow, BackupKind.Manual, 1,
                    new BackupCounts(1, 2, 0, 0),
                    Array.Empty<PluginManifestSnapshot>(),
                    new PermissionState(new Dictionary<string, IReadOnlyList<string>>())),
                []));

        public async Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default)
        {
            entered.TrySetResult();
            await gate.Task.WaitAsync(ct);
            return new RestoreResult([]);
        }
    }

    [Fact]
    public async Task BrowseCommand_is_disabled_and_ignored_while_restore_is_running()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var dlg = new FakeOpenFileDialog { Result = "other.recbak" };
        var vm = new RestoreDialogViewModel(new BlockingRestoreService(entered, gate), dlg, new FakeClock())
        {
            SourcePath = "first.recbak",
            Passphrase = "a-passphrase-long",
        };
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        vm.BrowseCommand.CanExecute(null).Should().BeTrue();
        var run = vm.RunCommand.ExecuteAsync(null);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsRunning.Should().BeTrue();
        vm.BrowseCommand.CanExecute(null).Should().BeFalse();
        await vm.BrowseCommand.ExecuteAsync(null);
        dlg.LastFilter.Should().BeNull("ExecuteAsync non consulta CanExecute: serve la guardia nel metodo");
        vm.SourcePath.Should().Be("first.recbak");

        gate.SetException(new RestoreException("busy"));
        await run;
        vm.BrowseCommand.CanExecute(null).Should().BeTrue("non è riuscito: si può scegliere un altro file");
    }

    private sealed class BlockingPreviewRestoreService(TaskCompletionSource entered, TaskCompletionSource<RestorePreview> gate) : IRestoreService
    {
        public int PreviewCalls { get; private set; }

        public async Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default)
        {
            PreviewCalls++;
            entered.TrySetResult();
            return await gate.Task.WaitAsync(ct);
        }

        public Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task PreviewCommand_discards_result_when_SourcePath_changes_during_decryption()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<RestorePreview>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = new RestoreDialogViewModel(new BlockingPreviewRestoreService(entered, gate), new FakeOpenFileDialog(), new FakeClock())
        {
            SourcePath = "first.recbak",
            Passphrase = "a-passphrase-long",
        };

        var preview = vm.PreviewCommand.ExecuteAsync(null);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.SourcePath = "second.recbak";

        gate.SetResult(new RestorePreview(
            new BackupManifest("2.7", "3.10.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), BackupKind.Manual, 1,
                new BackupCounts(1, 2, 0, 0),
                Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>())),
            []));
        await preview.WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsPreviewLoaded.Should().BeFalse();
        vm.Manifest.Should().BeNull();
        vm.RunCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task PreviewCommand_discards_result_when_Passphrase_changes_during_decryption()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource<RestorePreview>(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = new RestoreDialogViewModel(new BlockingPreviewRestoreService(entered, gate), new FakeOpenFileDialog(), new FakeClock())
        {
            SourcePath = "first.recbak",
            Passphrase = "a-passphrase-long",
        };

        var preview = vm.PreviewCommand.ExecuteAsync(null);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        vm.Passphrase = "another-passphrase-long";

        gate.SetResult(new RestorePreview(
            new BackupManifest("2.7", "3.10.0", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), BackupKind.Manual, 1,
                new BackupCounts(1, 2, 0, 0),
                Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>())),
            []));
        await preview.WaitAsync(TimeSpan.FromSeconds(5));

        vm.IsPreviewLoaded.Should().BeFalse();
        vm.Manifest.Should().BeNull();
        vm.RunCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task PreviewCommand_is_ignored_when_CanPreview_is_false()
    {
        var restore = new BlockingPreviewRestoreService(
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource<RestorePreview>(TaskCreationOptions.RunContinuationsAsynchronously));
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog(), new FakeClock())
        {
            SourcePath = "first.recbak",
            Passphrase = "",
        };

        vm.PreviewCommand.CanExecute(null).Should().BeFalse();
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        restore.PreviewCalls.Should().Be(0);
    }

    /// <summary>La lunghezza minima vale per una passphrase nuova. Qui si scrive quella di un backup: se è corta è sbagliata, e chi l'ha
    /// scritta deve sentirselo dire invece di guardare un pulsante spento.</summary>
    [Fact]
    public async Task A_short_passphrase_gets_an_answer_not_a_dead_button()
    {
        var vm = new RestoreDialogViewModel(new FakeRestoreService { PreviewThrows = new Recordum.Core.Backup.BackupException("invalid_passphrase") }, new FakeOpenFileDialog(), new FakeClock())
        {
            SourcePath = "first.recbak",
            Passphrase = "corta",
        };

        vm.PreviewCommand.CanExecute(null).Should().BeTrue();
        await vm.PreviewCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(Strings.Restore_Errors_InvalidPassphrase);
    }

    [Fact]
    public async Task UseUndoSnapshots_preselects_latest_hides_browse_and_allows_picking_earlier_copy()
    {
        var prevCulture = CultureInfo.CurrentCulture;
        var prevUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("it-IT");
        try
        {
            var latest = new PreRestoreSnapshot(
                "/backups/pre-restore-20261224-201200.recbak",
                new DateTime(2026, 12, 24, 20, 12, 0, DateTimeKind.Utc),
                new DateTime(2027, 1, 23, 20, 12, 0, DateTimeKind.Utc));
            var olderGood = new PreRestoreSnapshot(
                "/backups/pre-restore-20261224-200500.recbak",
                new DateTime(2026, 12, 24, 20, 5, 0, DateTimeKind.Utc),
                new DateTime(2027, 1, 23, 20, 5, 0, DateTimeKind.Utc));

            var open = new FakeOpenFileDialog { Result = "ignored.recbak" };
            var restore = new FakeRestoreService();
            var singleVm = new RestoreDialogViewModel(restore, open, new FakeClock(localTimeZone: TimeZoneInfo.Utc));
            singleVm.UseUndoSnapshots([latest]);

            singleVm.IsUndoMode.Should().BeTrue();
            singleVm.IsStandardMode.Should().BeFalse();
            singleVm.HasSingleUndoChoice.Should().BeTrue();
            singleVm.HasMultipleUndoChoices.Should().BeFalse();
            singleVm.SingleUndoLabel.Should().Be("24/12/2026, ore 20:12");
            singleVm.DialogTitle.Should().Be(Strings.Restore_Undo_Title);
            singleVm.PassphraseHint.Should().Be(Strings.Restore_Undo_PassphraseHint);
            singleVm.BrowseCommand.CanExecute(null).Should().BeFalse();
            await singleVm.BrowseCommand.ExecuteAsync(null);
            singleVm.SourcePath.Should().Be(latest.Path);

            var multiVm = new RestoreDialogViewModel(restore, open, new FakeClock(localTimeZone: TimeZoneInfo.Utc));
            multiVm.UseUndoSnapshots([latest, olderGood]);
            multiVm.HasSingleUndoChoice.Should().BeFalse();
            multiVm.HasMultipleUndoChoices.Should().BeTrue();
            multiVm.SourcePath.Should().Be(latest.Path);
            multiVm.Passphrase = "a-passphrase-long";
            await multiVm.PreviewCommand.ExecuteAsync(null);
            multiVm.IsPreviewLoaded.Should().BeTrue();

            multiVm.SourcePath = olderGood.Path;
            multiVm.IsPreviewLoaded.Should().BeFalse("cambiata la copia scelta, l'anteprima si rifà su quella");
            await multiVm.PreviewCommand.ExecuteAsync(null);
            await multiVm.RunCommand.ExecuteAsync(null);
            restore.LastRestoredPath.Should().Be(olderGood.Path);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
            CultureInfo.CurrentUICulture = prevUi;
        }
    }
}
