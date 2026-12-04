using FluentAssertions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Tests.Fixtures;
using Recordum.Presentation.ViewModels.Backup;
using Xunit;

namespace Recordum.Presentation.Tests.ViewModels.Backup;

public class RestoreDialogViewModelTests
{
    [Fact]
    public async Task PreviewCommand_populates_manifest_summary()
    {
        var restore = new FakeRestoreService();
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" });
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";

        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        vm.Manifest.Should().NotBeNull();
        vm.Manifest!.SchemaVersion.Should().Be("2.7");
        vm.Warnings.Should().BeEmpty();
        vm.IsPreviewLoaded.Should().BeTrue();
    }

    [Fact]
    public async Task RunCommand_disabled_until_preview_loaded()
    {
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" });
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
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" });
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
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog { Result = "x.recbak" });
        vm.BrowseCommand.Execute(null);
        vm.Passphrase = "a-passphrase-long";
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        await vm.RunCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Be(code == "busy" ? Strings.Restore_Errors_Busy : Strings.Restore_Errors_SwapFailed);
        vm.IsCompleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(SyncJoinState.Joined, true)]
    [InlineData(SyncJoinState.NotConfigured, false)]
    public async Task RestoreConfirmationMentionsSyncWhenActive(SyncJoinState state, bool expectedMention)
    {
        var sync = new StubSyncService(state);
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" }, sync);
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
        var vm = new RestoreDialogViewModel(new FakeRestoreService(), new FakeOpenFileDialog { Result = "x.recbak" }, new StubSyncService(SyncJoinState.Joined, throws: true));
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
        var vm = new RestoreDialogViewModel(new BlockingRestoreService(entered, gate), dlg)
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

        gate.SetResult();
        await run;
        vm.BrowseCommand.CanExecute(null).Should().BeTrue();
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
        var vm = new RestoreDialogViewModel(new BlockingPreviewRestoreService(entered, gate), new FakeOpenFileDialog())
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
        var vm = new RestoreDialogViewModel(new BlockingPreviewRestoreService(entered, gate), new FakeOpenFileDialog())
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
        var vm = new RestoreDialogViewModel(restore, new FakeOpenFileDialog())
        {
            SourcePath = "first.recbak",
            Passphrase = "short",
        };

        vm.PreviewCommand.CanExecute(null).Should().BeFalse();
        await vm.PreviewCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));

        restore.PreviewCalls.Should().Be(0);
    }
}
