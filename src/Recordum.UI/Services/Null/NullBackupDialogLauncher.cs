using Recordum.Presentation.ViewModels.Backup;

namespace Recordum.UI.Services.Null;

/// <summary>Segnaposto finché le pagine di backup e ripristino del telefono non arrivano al Task 9.</summary>
public sealed class NullBackupDialogLauncher : IBackupDialogLauncher
{
    public Task ShowBackupAsync() => Task.CompletedTask;

    public Task<bool> ShowRestoreAsync() => Task.FromResult(false);
}
