using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Sul telefono non si scelgono cartelle: i backup automatici vanno in due file (<see cref="IAutoBackupDocuments"/>).</summary>
public sealed class NullFolderPicker : IFolderPicker
{
    public bool IsAvailable => false;

    public Task<string?> PickFolderAsync(string? initialFolder) => Task.FromResult<string?>(null);
}
