using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Recordum.Core.Enums;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;

namespace Recordum.UI.Services;

/// <summary>Dove salvare un documento esportato, con la finestra di sistema. Senza una finestra sotto è come annullato.</summary>
public sealed class AvaloniaSaveFileDialog(Func<Window?> ownerResolver) : ISaveFileDialog
{
    public async Task<string?> PromptAsync(string suggestedFileName, ExportFormat format)
    {
        if (ownerResolver() is not { } owner) return null;
        using var file = await owner.StorageProvider.SaveFilePickerAsync(Options(suggestedFileName, format));
        return file is null ? null : await AvaloniaFileDialogs.LocalPathOrNoticeAsync(file, owner);
    }

    internal static FilePickerSaveOptions Options(string suggestedFileName, ExportFormat format)
    {
        var extension = ExportFileName.Extension(format);
        return new()
        {
            SuggestedFileName = suggestedFileName,
            DefaultExtension = extension[1..],
            FileTypeChoices = [new FilePickerFileType(Name(format)) { Patterns = [$"*{extension}"] }],
            ShowOverwritePrompt = true,
        };
    }

    private static string Name(ExportFormat format) => format switch
    {
        ExportFormat.Pdf => Strings.Export_Format_Pdf,
        ExportFormat.Html => Strings.Export_Format_Html,
        ExportFormat.Markdown => Strings.Export_Format_Markdown,
        ExportFormat.Csv => Strings.Export_Format_Csv,
        _ => Strings.Export_Format_Json,
    };
}
