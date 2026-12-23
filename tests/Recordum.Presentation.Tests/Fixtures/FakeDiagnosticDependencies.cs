using Recordum.Core.Abstractions.Security;
using Recordum.Plugins.Contracts.Hosting;
using Recordum.Plugins.Contracts.Manifest;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

// Shared fakes for tests that need to construct AboutViewModel and the backup pages.

public sealed class FakeBackupStoragePaths : IBackupStoragePaths
{
    /// <summary>La cartella dei dati finta.</summary>
    public string Root { get; init; } = "C:/fake";

    public string DatabasePath => $"{Root}/recordum.db";
    public string KeyFilePath => $"{Root}/db.key";
    public string SaltFilePath => $"{Root}/db.salt";
    public string AttachmentsDirectory => $"{Root}/attachments";
    public string BackupsDirectory => $"{Root}/backups";
    public string AutoBackupKeyPath => $"{Root}/autobackup.key";
    public string TempDirectory => $"{Root}/tmp";
}

public sealed class FakePluginManagerDiag : IPluginManager
{
    public List<PluginManifest> Manifests { get; } = [];
    public Task EnableAsync(PluginManifest manifest, CancellationToken ct = default) => Task.CompletedTask;
    public Task DisableAsync(string pluginId, CancellationToken ct = default) => Task.CompletedTask;
    public IReadOnlyCollection<string> ListEnabled() => [];
    public IReadOnlyList<PluginManifest> ListActivatedManifests() => Manifests;
}

public sealed class FakeClipboardDiag : IClipboard
{
    public string? LastText { get; private set; }
    public void SetText(string text) => LastText = text;
}
