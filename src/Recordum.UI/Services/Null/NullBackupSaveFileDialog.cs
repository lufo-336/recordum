using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Segnaposto finché il selettore di salvataggio SAF non arriva al Task 9: <c>null</c> = annullato.</summary>
public sealed class NullBackupSaveFileDialog : IBackupSaveFileDialog
{
    public Task<string?> PromptAsync(string defaultFileName, string filter) => Task.FromResult<string?>(null);
}
