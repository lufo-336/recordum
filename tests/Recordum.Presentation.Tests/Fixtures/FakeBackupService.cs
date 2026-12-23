using Recordum.Core.Backup;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeBackupService : IBackupService
{
    public List<(string Path, string Pass, BackupKind Kind)> Calls { get; } = [];
    public BackupOptions? LastOptions { get; private set; }
    public Exception? Throws { get; set; }

    /// <summary>Come il servizio vero: la consegna gira dopo la scrittura e prima dello storico, e un suo errore fa
    /// fallire il backup.</summary>
    public async Task<BackupResult> CreateAsync(string destinationPath, string passphrase, BackupOptions options, CancellationToken ct = default)
    {
        Calls.Add((destinationPath, passphrase, options.Kind));
        LastOptions = options;
        if (Throws is { } ex) throw ex;
        if (options.DeliverAsync is { } deliver) await deliver(ct);
        return (new BackupResult(
            Guid.NewGuid(), destinationPath, 1,
            new BackupManifest("2.7", "3.10.0", DateTime.UtcNow, options.Kind, 1,
                new BackupCounts(0, 0, 0, 0),
                Array.Empty<PluginManifestSnapshot>(),
                new PermissionState(new Dictionary<string, IReadOnlyList<string>>()))));
    }
}
