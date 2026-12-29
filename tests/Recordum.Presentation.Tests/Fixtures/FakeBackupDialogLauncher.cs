using Recordum.Core.Backup;
using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeBackupDialogLauncher : IBackupDialogLauncher
{
    public int BackupShown, RestoreShown, UndoRestoreShown;
    public IReadOnlyList<PreRestoreSnapshot> LastUndoSnapshots { get; private set; } = [];

    /// <summary>Dove finisce il backup; null = annullato.</summary>
    public string? SavedTo { get; set; }
    public Task<string?> ShowBackupAsync() { BackupShown++; return Task.FromResult(SavedTo); }

    public bool Restored { get; set; }
    public Task<bool> ShowRestoreAsync() { RestoreShown++; return Task.FromResult(Restored); }

    public Task<bool> ShowUndoRestoreAsync(IReadOnlyList<PreRestoreSnapshot> snapshots)
    {
        UndoRestoreShown++;
        LastUndoSnapshots = snapshots;
        return Task.FromResult(Restored);
    }

    public bool PassphraseSet { get; set; }
    public List<bool> AskedWhileOneExists { get; } = [];
    public Task<bool> ShowAutoBackupPassphraseAsync(bool replacesOne) { AskedWhileOneExists.Add(replacesOne); return Task.FromResult(PassphraseSet); }
}
