using Avalonia.Platform.Storage;
using Recordum.Data.Backup;
using Recordum.Presentation.Services;
using Recordum.UI.Services;

namespace Recordum.UI.Phone;

/// <summary>Selettore di salvataggio per il telefono: un percorso locale si scrive sul posto, un documento
/// (<c>content://</c>) passa da una copia temporanea in <paramref name="tempDirectory"/> e si consegna al commit.</summary>
public sealed class PhoneBackupSaveFileDialog : IBackupSaveFileDialog
{
    private readonly Func<FilePickerSaveOptions, Task<IPickedDocument?>> _pickSave;
    private readonly string _tempDirectory;

    public PhoneBackupSaveFileDialog(
        Func<FilePickerSaveOptions, Task<IPickedDocument?>> pickSave,
        string tempDirectory)
    {
        _pickSave = pickSave ?? throw new ArgumentNullException(nameof(pickSave));
        _tempDirectory = !string.IsNullOrWhiteSpace(tempDirectory)
            ? tempDirectory
            : throw new ArgumentException("Temp directory is required.", nameof(tempDirectory));
        SweepOrphans(_tempDirectory);
    }

    public async Task<BackupSaveTarget?> PromptAsync(string defaultFileName, string filter)
    {
        var ext = Path.GetExtension(defaultFileName);
        // Misurato sul Galaxy: il selettore su Android aggiunge DefaultExtension a SuggestedFileName (altrimenti esce .recbak.recbak).
        var suggestedName = string.IsNullOrEmpty(ext) ? defaultFileName : Path.GetFileNameWithoutExtension(defaultFileName);
        var file = await _pickSave(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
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
            await using (var src = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await using (var dst = await file.OpenWriteAsync().ConfigureAwait(false))
            {
                await src.CopyToAsync(dst, ct).ConfigureAwait(false);
                await dst.FlushAsync(ct).ConfigureAwait(false);
            }
            // Solo a consegna riuscita: se lancia, il ViewModel chiama Discard nello stesso finally.
            DeleteQuietly(tempPath);
            DisposeFile();
        }

        void Discard()
        {
            DeleteQuietly(tempPath);
            DisposeFile();
        }

        return new BackupSaveTarget(tempPath, display, CommitAsync, Discard);
    }

    private static void SweepOrphans(string tempDirectory)
    {
        try
        {
            if (!Directory.Exists(tempDirectory)) return;
            foreach (var file in Directory.EnumerateFiles(tempDirectory, "recordum-save-*"))
                SecureWipe.DeleteFile(file);
        }
#pragma warning disable CA1031 // pulizia best-effort di copie orfane da processi terminati
        catch (Exception) { }
#pragma warning restore CA1031
    }

    // Lo stesso selettore salva anche l'esportazione in chiaro dell'unione: la copia si sovrascrive prima di sparire.
    private static void DeleteQuietly(string path) => SecureWipe.DeleteFile(path);

    private static void DisposeQuietly(IPickedDocument file)
    {
        try { file.Dispose(); }
#pragma warning disable CA1031 // la chiusura del documento non deve rilanciare errori
        catch (Exception) { }
#pragma warning restore CA1031
    }
}
