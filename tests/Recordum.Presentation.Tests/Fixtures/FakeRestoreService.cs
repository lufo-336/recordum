using Recordum.Core.Backup;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeRestoreService : IRestoreService
{
    public IReadOnlyList<string> Unavailable { get; set; } = [];
    public Exception? RestoreThrows { get; set; }
    public IReadOnlyList<string> InactivePlugins { get; set; } = [];
    public Exception? PreviewThrows { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public BackupCounts Counts { get; set; } = new(1, 2, 0, 0);
    public string? LastRestoredPath { get; private set; }

    public Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default)
        => PreviewThrows is { } ex ? Task.FromException<RestorePreview>(ex) : Task.FromResult(new RestorePreview(
            new BackupManifest("2.7", "3.10.0", CreatedAtUtc, BackupKind.Manual, 1,
                Counts,
                Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>())),
            InactivePlugins));

    public Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default)
    {
        LastRestoredPath = sourcePath;
        return RestoreThrows is { } ex ? Task.FromException<RestoreResult>(ex) : Task.FromResult(new RestoreResult(Unavailable));
    }
}
