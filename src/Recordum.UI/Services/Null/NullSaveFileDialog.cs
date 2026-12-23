using Recordum.Core.Enums;
using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Il telefono non esporta ancora: per chi lo chiama è come se l'utente avesse annullato.</summary>
public sealed class NullSaveFileDialog : ISaveFileDialog
{
    public Task<string?> PromptAsync(string suggestedFileName, ExportFormat format) => Task.FromResult<string?>(null);
}
