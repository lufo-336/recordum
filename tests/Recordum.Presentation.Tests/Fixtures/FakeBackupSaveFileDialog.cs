using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeBackupSaveFileDialog : IBackupSaveFileDialog
{
    /// <summary>Un percorso vero (computer): diventa <see cref="BackupSaveTarget.Local"/>.</summary>
    public string? Result { get; set; }
    /// <summary>Un bersaglio completo (telefono); vince su <see cref="Result"/>.</summary>
    public BackupSaveTarget? Target { get; set; }
    public string? LastSuggestedName { get; private set; }
    public string? LastFilter { get; private set; }
    public Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter)
    {
        LastSuggestedName = defaultFileName;
        LastFilter = filter;
        return Task.FromResult(Target ?? (Result is null ? null : BackupSaveTarget.Local(Result)));
    }
}
