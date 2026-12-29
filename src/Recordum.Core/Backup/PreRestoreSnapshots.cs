using System.Globalization;

namespace Recordum.Core.Backup;

/// <summary>Una copia di sicurezza fatta automaticamente prima di un ripristino (<c>pre-restore-*.recbak</c>), valida per
/// <see cref="PreRestoreSnapshots.RetentionDays"/> giorni (TEL5-38).</summary>
public sealed record PreRestoreSnapshot(string Path, DateTime CreatedAtUtc, DateTime ExpiresAtUtc);

/// <summary>Nomi, elenco e scadenza a 30 giorni delle copie di sicurezza <c>pre-restore-*.recbak</c> (TEL5-38): durano 30 giorni
/// invece di «le ultime due», così chi prova tre backup sbagliati di fila non perde proprio la copia buona.</summary>
public static class PreRestoreSnapshots
{
    public const int RetentionDays = 30;
    public const string Prefix = "pre-restore-";
    public const string Extension = ".recbak";
    public const string Pattern = Prefix + "*" + Extension;
    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>Il percorso per una nuova copia di sicurezza: se nello stesso secondo ce n'è già una, non la sovrascrive.</summary>
    public static string NextPath(string backupsDirectory, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupsDirectory);
        var stamp = now.UtcDateTime.ToString(StampFormat, CultureInfo.InvariantCulture);
        var candidate = Path.Combine(backupsDirectory, $"{Prefix}{stamp}{Extension}");
        for (var n = 2; File.Exists(candidate); n++)
            candidate = Path.Combine(backupsDirectory, $"{Prefix}{stamp}-{n}{Extension}");
        return candidate;
    }

    /// <summary>Elenca le copie <c>pre-restore-*.recbak</c> ancora valide (dalla più recente alla più vecchia) e cancella quelle
    /// scadute da almeno <see cref="RetentionDays"/> giorni.</summary>
    public static IReadOnlyList<PreRestoreSnapshot> ListAndPrune(string backupsDirectory, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(backupsDirectory) || !Directory.Exists(backupsDirectory))
            return [];

        var utcNow = nowUtc.Kind == DateTimeKind.Utc ? nowUtc : nowUtc.ToUniversalTime();
        List<PreRestoreSnapshot> valid = [];
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(backupsDirectory, Pattern); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }

        foreach (var file in files)
        {
            FileInfo info;
            try
            {
                info = new FileInfo(file);
                if (!info.Exists || info.Length <= 0) continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            var createdUtc = ParseCreatedUtc(info);
            var expiresUtc = createdUtc.AddDays(RetentionDays);
            if (expiresUtc <= utcNow)
            {
                try { info.Delete(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                continue;
            }

            valid.Add(new PreRestoreSnapshot(info.FullName, createdUtc, expiresUtc));
        }

        return valid
            .OrderByDescending(s => s.CreatedAtUtc)
            .ThenByDescending(s => SequenceOf(s.Path))
            .ThenByDescending(s => Path.GetFileName(s.Path), StringComparer.Ordinal)
            .ToArray();
    }

    private static int SequenceOf(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        var afterStamp = Prefix.Length + StampFormat.Length;
        return stem.Length > afterStamp + 1
            && stem[afterStamp] == '-'
            && int.TryParse(stem.AsSpan(afterStamp + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                ? n
                : 0;
    }

    private static DateTime ParseCreatedUtc(FileInfo info)
    {
        var stem = Path.GetFileNameWithoutExtension(info.Name);
        if (stem.StartsWith(Prefix, StringComparison.Ordinal)
            && stem.Length >= Prefix.Length + StampFormat.Length
            && DateTime.TryParseExact(
                stem.AsSpan(Prefix.Length, StampFormat.Length),
                StampFormat,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        return DateTime.SpecifyKind(info.LastWriteTimeUtc, DateTimeKind.Utc);
    }
}
