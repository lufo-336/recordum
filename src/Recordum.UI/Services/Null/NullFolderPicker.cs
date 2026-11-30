using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Sul telefono la cartella del backup automatico arriva solo nell'onda 5: <c>null</c> = annullato.</summary>
public sealed class NullFolderPicker : IFolderPicker
{
    public bool IsAvailable => false;

    public Task<string?> PickFolderAsync(string? initialFolder) => Task.FromResult<string?>(null);
}
