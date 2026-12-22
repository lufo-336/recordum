using Recordum.Presentation.ViewModels.Export;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeExportDialogLauncher : IExportDialogLauncher
{
    public bool IsAvailable { get; set; } = true;
    public List<(Guid Id, string Name, bool IsGroup)> Nodes { get; } = [];
    public int LibraryCount { get; private set; }

    public Task ShowForNodeAsync(Guid nodeId, string name, bool isGroup)
    {
        Nodes.Add((nodeId, name, isGroup));
        return Task.CompletedTask;
    }

    public Task ShowForLibraryAsync()
    {
        LibraryCount++;
        return Task.CompletedTask;
    }
}
