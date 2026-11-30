using Avalonia.Platform.Storage;
using Recordum.Presentation.Services;
using Recordum.UI.Services;

namespace Recordum.UI.Phone;

/// <summary>Selettore di salvataggio per il telefono: un percorso locale si scrive sul posto, un documento
/// (<c>content://</c>) passa da una copia temporanea in <paramref name="tempDirectory"/> e si consegna al commit.</summary>
public sealed class PhoneBackupSaveFileDialog(
    Func<FilePickerSaveOptions, Task<IPickedDocument?>> pickSave,
    string tempDirectory) : IBackupSaveFileDialog
{
    private readonly Func<FilePickerSaveOptions, Task<IPickedDocument?>> _pickSave =
        pickSave ?? throw new ArgumentNullException(nameof(pickSave));
    private readonly string _tempDirectory =
        !string.IsNullOrWhiteSpace(tempDirectory)
            ? tempDirectory
            : throw new ArgumentException("Temp directory is required.", nameof(tempDirectory));

    public async Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter)
    {
        var ext = Path.GetExtension(defaultFileName);
        var file = await _pickSave(new FilePickerSaveOptions
        {
            SuggestedFileName = defaultFileName,
            DefaultExtension = ext is { Length: > 1 } ? ext[1..] : "recbak",
            FileTypeChoices = AvaloniaFileDialogs.ParseFilter(filter),
        }).ConfigureAwait(false);
        if (file is null) return null;

        if (file.LocalPath is { } localPath)
        {
            DisposeQuietly(file);
            return BackupSaveTarget.Local(localPath);
        }

        Directory.CreateDirectory(_tempDirectory);
        var tempPath = Path.Combine(_tempDirectory, $"recordum-save-{Guid.NewGuid():N}{ext}");
        var display = string.IsNullOrWhiteSpace(file.Name) ? defaultFileName : file.Name;
        var disposed = 0;

        void DisposeFile()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            DisposeQuietly(file);
        }

        async Task CommitAsync(CancellationToken ct)
        {
            try
            {
                await using (var src = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                await using (var dst = await file.OpenWriteAsync().ConfigureAwait(false))
                {
                    await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                    await dst.FlushAsync(ct).ConfigureAwait(false);
                }
            }
            finally
            {
                DeleteQuietly(tempPath);
                DisposeFile();
            }
        }

        // Solo la copia: il documento resta aperto per un secondo "Esegui" dopo un errore (il ViewModel tiene il
        // bersaglio); si chiude con la consegna.
        void Discard() => DeleteQuietly(tempPath);

        return new BackupSaveTarget(tempPath, display, CommitAsync, Discard);
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
#pragma warning disable CA1031 // la pulizia della copia temporanea non deve rilanciare errori
        catch (Exception) { }
#pragma warning restore CA1031
    }

    private static void DisposeQuietly(IPickedDocument file)
    {
        try { file.Dispose(); }
#pragma warning disable CA1031 // la chiusura del documento non deve rilanciare errori
        catch (Exception) { }
#pragma warning restore CA1031
    }
}
