using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Segnaposto finché il selettore di documenti Android non arriva al Task 9: annullato.</summary>
public sealed class NullOpenFileDialog : IOpenFileDialog
{
    public Task<string?> PromptAsync(string filter) => Task.FromResult<string?>(null);

    public Task<string[]> PromptMultipleAsync(string filter) => Task.FromResult(Array.Empty<string>());
}
