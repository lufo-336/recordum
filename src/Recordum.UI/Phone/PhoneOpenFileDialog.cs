using Avalonia.Platform.Storage;
using Recordum.Data.Backup;
using Recordum.Presentation.Services;
using Recordum.UI.Services;

namespace Recordum.UI.Phone;

/// <summary>Selettore di apertura per il telefono: un percorso locale si usa direttamente, un documento
/// (<c>content://</c>) viene copiato in una sottocartella di <paramref name="tempDirectory"/> e pulito alla
/// richiesta successiva o al <see cref="Dispose"/>.</summary>
public sealed class PhoneOpenFileDialog : IOpenFileDialog, IDisposable
{
    private readonly Func<FilePickerOpenOptions, Task<IReadOnlyList<IPickedDocument>>> _pickOpen;
    private readonly string _tempDirectory;
    private readonly List<string> _tempFolders = [];

    public PhoneOpenFileDialog(
        Func<FilePickerOpenOptions, Task<IReadOnlyList<IPickedDocument>>> pickOpen,
        string tempDirectory)
    {
        _pickOpen = pickOpen ?? throw new ArgumentNullException(nameof(pickOpen));
        _tempDirectory = !string.IsNullOrWhiteSpace(tempDirectory)
            ? tempDirectory
            : throw new ArgumentException("Temp directory is required.", nameof(tempDirectory));
        SweepOrphans(_tempDirectory);
    }

    public async Task<string?> PromptAsync(string filter) =>
        (await PickAsync(filter, multiple: false).ConfigureAwait(false)).FirstOrDefault();

    public async Task<string[]> PromptMultipleAsync(string filter) =>
        [.. await PickAsync(filter, multiple: true).ConfigureAwait(false)];

    private async Task<List<string>> PickAsync(string filter, bool multiple)
    {
        var files = await _pickOpen(new FilePickerOpenOptions
        {
            AllowMultiple = multiple,
            FileTypeFilter = AvaloniaFileDialogs.ParseFilter(filter),
        }).ConfigureAwait(false);
        if (files is null || files.Count == 0) return [];

        CleanupTempFolders();

        var paths = new List<string>(files.Count);
        var createdFolders = new List<string>();
        try
        {
            foreach (var file in files)
            {
                if (file.LocalPath is { } localPath)
                {
                    paths.Add(localPath);
                    continue;
                }

                var folder = Path.Combine(_tempDirectory, $"recordum-open-{Guid.NewGuid():N}");
                Directory.CreateDirectory(folder);
                createdFolders.Add(folder);

                var destPath = Path.Combine(folder, SanitizeFileName(file.Name));
                await using (var src = await file.OpenReadAsync().ConfigureAwait(false))
                await using (var dst = new FileStream(destPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await src.CopyToAsync(dst).ConfigureAwait(false);
                }
                paths.Add(destPath);
            }
            lock (_tempFolders) _tempFolders.AddRange(createdFolders);
            return paths;
        }
        catch
        {
            foreach (var folder in createdFolders)
                SecureWipe.DeleteDirectory(folder);
            throw;
        }
        finally
        {
            foreach (var file in files)
                DisposeQuietly(file);
        }
    }

    public void Dispose() => CleanupTempFolders();

    private static void SweepOrphans(string tempDirectory)
    {
        try
        {
            if (!Directory.Exists(tempDirectory)) return;
            foreach (var dir in Directory.EnumerateDirectories(tempDirectory, "recordum-open-*"))
                SecureWipe.DeleteDirectory(dir);
        }
#pragma warning disable CA1031 // pulizia best-effort di cartelle orfane da processi terminati
        catch (Exception) { }
#pragma warning restore CA1031
    }

    private void CleanupTempFolders()
    {
        List<string> snapshot;
        lock (_tempFolders)
        {
            if (_tempFolders.Count == 0) return;
            snapshot = [.. _tempFolders];
            _tempFolders.Clear();
        }

        foreach (var folder in snapshot)
        {
            // Le copie possono essere in chiaro (lo zip dell'unione esportato): si sovrascrivono prima di sparire.
            SecureWipe.DeleteDirectory(folder);
        }
    }

    private static string SanitizeFileName(string? name)
    {
        var fileName = Path.GetFileName(name);
        if (string.IsNullOrWhiteSpace(fileName)) return "file";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = fileName.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0)
                chars[i] = '_';
        }
        var sanitized = new string(chars);
        return string.IsNullOrWhiteSpace(sanitized) || sanitized is "." or ".." ? "file" : sanitized;
    }

    private static void DisposeQuietly(IPickedDocument file)
    {
        try { file.Dispose(); }
#pragma warning disable CA1031 // la chiusura del documento non deve rilanciare errori
        catch (Exception) { }
#pragma warning restore CA1031
    }
}
