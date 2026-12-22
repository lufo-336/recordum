using Recordum.Presentation.ViewModels.Export;

namespace Recordum.UI.Services.Null;

/// <summary>Sul telefono l'esportazione non c'è ancora: <see cref="IsAvailable"/> toglie le sue porte.</summary>
public sealed class NullExportDialogLauncher : IExportDialogLauncher
{
    public bool IsAvailable => false;

    public Task ShowForNodeAsync(Guid nodeId, string name, bool isGroup) => Task.CompletedTask;

    public Task ShowForLibraryAsync() => Task.CompletedTask;
}
