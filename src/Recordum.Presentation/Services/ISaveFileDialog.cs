using Recordum.Core.Enums;

namespace Recordum.Presentation.Services;

/// <summary>La finestra di sistema che chiede dove salvare un documento esportato. Scrivere tocca a
/// <see cref="ExportFileWriter"/>: qui si sceglie soltanto.</summary>
public interface ISaveFileDialog
{
    /// <summary>Il percorso scelto; <c>null</c> = annullato.</summary>
    Task<string?> PromptAsync(string suggestedFileName, ExportFormat format);
}
