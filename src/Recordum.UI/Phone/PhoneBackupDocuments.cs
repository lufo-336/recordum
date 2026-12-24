using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Data.Backup;
using Recordum.Presentation.Resources;
using Recordum.Presentation.Services;
using Recordum.UI.Services;

namespace Recordum.UI.Phone;

/// <summary>I due file (di solito su Google Drive) che il telefono riscrive a turno per i backup automatici. Riscrivere un
/// documento prima lo svuota: se Android chiude l'app a meta' quel file e' perso, quindi <b>l'ultimo file buono non si tocca
/// mai</b>, si scrive sempre sull'altro.</summary>
public sealed class PhoneBackupDocuments : IAutoBackupDocuments, IAutoBackupDestination
{
    /// <summary>I due segnalibri coi nomi e quale dei due e' l'ultimo buono (JSON). Resta di questo dispositivo: un ripristino non
    /// porta sul telefono i file di un altro.</summary>
    public const string SettingKey = "backup.auto.documents";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Func<FilePickerSaveOptions, Task<IPickedDocument?>> _pickSave;
    private readonly Func<string, Task<IPickedDocument?>> _reopen;
    private readonly IServiceScopeFactory _scopes;
    private readonly AutoBackupGate _gate;
    private readonly string _tempDirectory;

    /// <param name="pickSave">Il selettore di sistema che crea un documento; <c>null</c> = annullato.</param>
    /// <param name="reopen">Riapre un documento dal suo segnalibro, senza selettore; <c>null</c> = segnalibro illeggibile.</param>
    public PhoneBackupDocuments(
        Func<FilePickerSaveOptions, Task<IPickedDocument?>> pickSave,
        Func<string, Task<IPickedDocument?>> reopen,
        IServiceScopeFactory scopes,
        AutoBackupGate gate,
        string tempDirectory)
    {
        _pickSave = pickSave ?? throw new ArgumentNullException(nameof(pickSave));
        _reopen = reopen ?? throw new ArgumentNullException(nameof(reopen));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
        _tempDirectory = !string.IsNullOrWhiteSpace(tempDirectory)
            ? tempDirectory
            : throw new ArgumentException("Temp directory is required.", nameof(tempDirectory));
    }

    /// <summary>Drive mostra il contenuto nuovo un attimo dopo la scrittura: se la rilettura non torna si aspetta e si rilegge, una
    /// volta per ogni attesa, prima di dire che non e' riuscito.</summary>
    internal IReadOnlyList<TimeSpan> RereadAfter { get; init; } =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(6)];

    public bool IsAvailable => true;

    public async Task<AutoBackupFiles?> GetAsync(CancellationToken ct = default)
    {
        var state = await ReadStateAsync(ct).ConfigureAwait(false);
        return state is null ? null : new AutoBackupFiles(state.Files[0].Name, state.Files[1].Name, state.Place);
    }

    public async Task<AutoBackupFilesPick> PickAsync(CancellationToken ct = default)
    {
        var picked = new List<(IPickedDocument Doc, string? Bookmark, string Suggested)>(2);
        var chosen = false;

        try
        {
            for (var i = 0; i < 2; i++)
            {
                ct.ThrowIfCancellationRequested();
#pragma warning disable CA1863 // la cultura può cambiare nei test
                var suggested = string.Format(CultureInfo.CurrentCulture, Strings.Backup_Settings_Files_Name, i + 1);
#pragma warning restore CA1863
                var doc = await _pickSave(new FilePickerSaveOptions
                {
                    SuggestedFileName = suggested,
                    DefaultExtension = "recbak",
                    FileTypeChoices = AvaloniaFileDialogs.ParseFilter(Strings.Backup_FileFilter),
                }).ConfigureAwait(false);

                if (doc is null) return AutoBackupFilesPick.Cancelled;
                picked.Add((doc, null, suggested));

                string? bookmark;
                try
                {
                    bookmark = await doc.KeepAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    return AutoBackupFilesPick.NotReusable;
                }
                if (string.IsNullOrWhiteSpace(bookmark)) return AutoBackupFilesPick.NotReusable;

                picked[i] = (doc, bookmark, suggested);
            }

            var (doc0, bm0, sug0) = (picked[0].Doc, picked[0].Bookmark!, picked[0].Suggested);
            var (doc1, bm1, sug1) = (picked[1].Doc, picked[1].Bookmark!, picked[1].Suggested);
            if (bm0 == bm1) return AutoBackupFilesPick.SameFile;

            var name0 = string.IsNullOrWhiteSpace(doc0.Name) ? $"{sug0}.recbak" : doc0.Name;
            var name1 = string.IsNullOrWhiteSpace(doc1.Name) ? $"{sug1}.recbak" : doc1.Name;
            var place = ClassifyPlace(doc0.Provider, doc1.Provider);

            using (await _gate.EnterAsync(ct).ConfigureAwait(false))
            {
                var previous = await ReadStateAsync(ct).ConfigureAwait(false);
                var lastGood = await DecideLastGoodAsync(previous, doc0, bm0, doc1, bm1, ct).ConfigureAwait(false);
                var next = new SavedState([new SavedFile(bm0, name0), new SavedFile(bm1, name1)], place, lastGood);
                await WriteStateAsync(next, ct).ConfigureAwait(false);
                chosen = true;

                if (previous is not null)
                {
                    foreach (var old in previous.Files)
                    {
                        if (old.Bookmark == bm0 || old.Bookmark == bm1) continue;
                        await ReleaseBookmarkQuietlyAsync(old.Bookmark).ConfigureAwait(false);
                    }
                }
            }

            return AutoBackupFilesPick.Chosen;
        }
        finally
        {
            if (!chosen && picked.Count > 0)
                await CleanupRejectedPickAsync(picked).ConfigureAwait(false);

            foreach (var item in picked)
                DisposeQuietly(item.Doc);
        }
    }

    public async Task<AutoBackupPlace?> NextAsync(CancellationToken ct = default)
    {
        var state = await ReadStateAsync(ct).ConfigureAwait(false);
        if (state is null) return null;

        var targetIndex = state.LastGood == 0 ? 1 : 0;
        var target = state.Files[targetIndex];
        var expectedFirst = state.Files[0].Bookmark;
        var expectedSecond = state.Files[1].Bookmark;

        Directory.CreateDirectory(_tempDirectory);
        var tempPath = Path.Combine(_tempDirectory, $"recordum-auto-{Guid.NewGuid():N}.recbak");

        return new AutoBackupPlace(
            tempPath,
            new BackupOptions(
                BackupKind.Auto,
                target.Name,
                deliverCt => DeliverAsync(tempPath, targetIndex, target.Bookmark, expectedFirst, expectedSecond, deliverCt)));
    }

    private async Task DeliverAsync(
        string tempPath,
        int targetIndex,
        string bookmark,
        string expectedFirst,
        string expectedSecond,
        CancellationToken ct)
    {
        IPickedDocument? doc = null;
        try
        {
            try
            {
                doc = await _reopen(bookmark).ConfigureAwait(false)
                    ?? throw new IOException($"Could not reopen document '{bookmark}'.");

                byte[] expectedHash;
                using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                await using (var src = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
                await using (var dst = await doc.OpenWriteAsync().ConfigureAwait(false))
                {
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                    {
                        hasher.AppendData(buffer, 0, read);
                        await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    }
                    await dst.FlushAsync(ct).ConfigureAwait(false);
                    expectedHash = hasher.GetHashAndReset();
                }

                var verified = await MatchesHashAsync(doc, expectedHash, ct).ConfigureAwait(false);
                for (var i = 0; !verified && i < RereadAfter.Count; i++)
                {
                    await Task.Delay(RereadAfter[i], ct).ConfigureAwait(false);
                    verified = await MatchesHashAsync(doc, expectedHash, ct).ConfigureAwait(false);
                }
                if (!verified)
                    throw new IOException("Delivered backup did not match the temporary copy.");
            }
            catch (Exception ex) when (ex is not IOException and not OperationCanceledException)
            {
                // Un guasto di Android è spesso un'eccezione Java: va girata in IOException per la pagina Impostazioni.
                throw new IOException(ex.Message, ex);
            }

            var current = await ReadStateAsync(ct).ConfigureAwait(false);
            if (current is not null
                && current.Files[0].Bookmark == expectedFirst
                && current.Files[1].Bookmark == expectedSecond)
            {
                await WriteStateAsync(current with { LastGood = targetIndex }, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            if (doc is not null) DisposeQuietly(doc);
            DeleteTempQuietly(tempPath);
        }
    }

    private static async Task<bool> MatchesHashAsync(IPickedDocument doc, byte[] expectedHash, CancellationToken ct)
    {
        await using var stream = await doc.OpenReadAsync().ConfigureAwait(false);
        var actualHash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private async Task<SavedState?> ReadStateAsync(CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
        var raw = await settings.GetAsync(SettingKey, ct).ConfigureAwait(false);
        return ParseState(raw);
    }

    private async Task WriteStateAsync(SavedState state, CancellationToken ct)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<IAppSettingService>();
        var json = JsonSerializer.Serialize(state, JsonOptions);
        await settings.SetAsync(SettingKey, json, ct).ConfigureAwait(false);
    }

    private static SavedState? ParseState(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            var state = JsonSerializer.Deserialize<SavedState>(raw, JsonOptions);
            if (state?.Files is not { Length: 2 }) return null;
            var (first, second) = (state.Files[0], state.Files[1]);
            if (first is null || second is null) return null;
            if (string.IsNullOrWhiteSpace(first.Bookmark) || string.IsNullOrWhiteSpace(second.Bookmark)) return null;
            if (string.IsNullOrWhiteSpace(first.Name) || string.IsNullOrWhiteSpace(second.Name)) return null;
            if (!Enum.IsDefined(state.Place)) return null;
            if (state.LastGood is not (null or 0 or 1)) return null;
            return state;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task<int?> DecideLastGoodAsync(
        SavedState? previous, IPickedDocument doc0, string bm0, IPickedDocument doc1, string bm1, CancellationToken ct)
    {
        if (previous?.LastGood is { } prevGood)
        {
            var goodBookmark = previous.Files[prevGood].Bookmark;
            if (bm0 == goodBookmark) return 0;
            if (bm1 == goodBookmark) return 1;
        }

        var has0 = !await IsEmptyAsync(doc0, ct).ConfigureAwait(false);
        var has1 = !await IsEmptyAsync(doc1, ct).ConfigureAwait(false);
        if (!has0 && !has1) return null;
        if (has0 != has1) return has0 ? 0 : 1;

        var mod0 = await GetModifiedOrMinAsync(doc0).ConfigureAwait(false);
        var mod1 = await GetModifiedOrMinAsync(doc1).ConfigureAwait(false);
        return mod0 >= mod1 ? 0 : 1;
    }

    private static async Task<bool> IsEmptyAsync(IPickedDocument doc, CancellationToken ct)
    {
        try
        {
            await using var stream = await doc.OpenReadAsync().ConfigureAwait(false);
            var buffer = new byte[1];
            return await stream.ReadAsync(buffer, ct).ConfigureAwait(false) == 0;
        }
#pragma warning disable CA1031 // una lettura fallita conta come pieno per non cancellare un file esistente
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
#pragma warning restore CA1031
    }

    private static async Task<DateTimeOffset> GetModifiedOrMinAsync(IPickedDocument doc)
    {
        try
        {
            return await doc.GetModifiedAsync().ConfigureAwait(false) ?? DateTimeOffset.MinValue;
        }
#pragma warning disable CA1031 // data mancante o errore del provider vale la data più vecchia
        catch (Exception)
        {
            return DateTimeOffset.MinValue;
        }
#pragma warning restore CA1031
    }

    private async Task ReleaseBookmarkQuietlyAsync(string bookmark)
    {
        IPickedDocument? doc = null;
        try
        {
            doc = await _reopen(bookmark).ConfigureAwait(false);
            if (doc is not null)
                await doc.ReleaseAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // lasciare un permesso vecchio è best-effort
        catch (Exception) { }
#pragma warning restore CA1031
        finally
        {
            if (doc is not null) DisposeQuietly(doc);
        }
    }

    private async Task CleanupRejectedPickAsync(List<(IPickedDocument Doc, string? Bookmark, string Suggested)> picked)
    {
        SavedState? inUse = null;
        var readInUse = false;
        try
        {
            inUse = await ReadStateAsync(CancellationToken.None).ConfigureAwait(false);
            readInUse = true;
        }
#pragma warning disable CA1031 // se non si legge la scelta in uso, non si cancella niente
        catch (Exception) { }
#pragma warning restore CA1031

        if (!readInUse) return;

        foreach (var (doc, bookmark, _) in picked)
        {
            if (inUse is not null && bookmark is not null
                && (inUse.Files[0].Bookmark == bookmark || inUse.Files[1].Bookmark == bookmark))
            {
                continue;
            }

            if (await IsEmptyAsync(doc, CancellationToken.None).ConfigureAwait(false))
            {
                try { await doc.DeleteAsync().ConfigureAwait(false); }
#pragma warning disable CA1031 // un file vuoto non cancellabile non deve fermare il rilascio o cambiare l'esito
                catch (Exception) { }
#pragma warning restore CA1031
            }

            if (bookmark is null) continue;   // nessun permesso preso adesso; se il file era già in uso, il suo resta
            try { await doc.ReleaseAsync().ConfigureAwait(false); }
#pragma warning disable CA1031 // lasciare il permesso è best-effort
            catch (Exception) { }
#pragma warning restore CA1031
        }
    }

    private static AutoBackupFilesPlace ClassifyPlace(string firstProvider, string secondProvider)
    {
        const string drive = "com.google.android.apps.docs.storage";
        if (firstProvider == drive && secondProvider == drive)
            return AutoBackupFilesPlace.GoogleDrive;
        if (IsPhoneProvider(firstProvider) && IsPhoneProvider(secondProvider))
            return AutoBackupFilesPlace.ThisPhone;
        return AutoBackupFilesPlace.Elsewhere;
    }

    private static bool IsPhoneProvider(string provider) => provider is
        "com.android.externalstorage.documents" or
        "com.android.providers.downloads.documents" or
        "com.android.providers.media.documents";

    private static void DeleteTempQuietly(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void DisposeQuietly(IPickedDocument doc)
    {
        try { doc.Dispose(); }
#pragma warning disable CA1031 // la chiusura del documento non deve rilanciare errori
        catch (Exception) { }
#pragma warning restore CA1031
    }

    private sealed record SavedFile(string Bookmark, string Name);

    private sealed record SavedState(SavedFile[] Files, AutoBackupFilesPlace Place, int? LastGood);
}
