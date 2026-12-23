using Recordum.Core.Enums;
using Recordum.Presentation.Services;

namespace Recordum.Presentation.Tests.Fixtures;

/// <summary>Il selettore di sistema: risponde col percorso dato (null = annullato) e ricorda che nome gli è stato proposto.</summary>
public sealed class FakeSaveFileDialog : ISaveFileDialog
{
    public string? Result { get; set; }
    public List<(string Name, ExportFormat Format)> Asked { get; } = [];

    public Task<string?> PromptAsync(string suggestedFileName, ExportFormat format)
    {
        Asked.Add((suggestedFileName, format));
        return Task.FromResult(Result);
    }
}
