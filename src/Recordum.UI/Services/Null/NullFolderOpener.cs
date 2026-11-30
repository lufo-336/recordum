using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Sul telefono non c'è "Apri cartella" nel file manager: no-op (Task 9 toglie la riga se non disponibile).</summary>
public sealed class NullFolderOpener : IFolderOpener
{
    public bool IsAvailable => false;

    public Task OpenAsync(string folder) => Task.CompletedTask;
}
