using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Recordum.Presentation.Services;

namespace Recordum.UI.Services;

/// <summary>Gemella di <c>WpfBackupSaveFileDialog</c> su <c>StorageProvider</c>.</summary>
public sealed class AvaloniaBackupSaveFileDialog(Func<Window?> ownerResolver) : IBackupSaveFileDialog
{
    public async Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter)
    {
        if (ownerResolver() is not { } owner) return null;
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = defaultFileName,
            DefaultExtension = Path.GetExtension(defaultFileName) is { Length: > 1 } ext ? ext[1..] : "recbak",
            FileTypeChoices = AvaloniaFileDialogs.ParseFilter(filter),
        });
        if (file is null) return null;
        using (file)
        {
            var path = await AvaloniaFileDialogs.LocalPathOrNoticeAsync(file, owner);
            return path is null ? null : BackupSaveTarget.Local(path);
        }
    }
}
