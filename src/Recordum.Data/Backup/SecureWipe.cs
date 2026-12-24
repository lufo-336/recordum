namespace Recordum.Data.Backup;

/// <summary>
/// Best-effort secure deletion: overwrites a file's bytes with zeros before unlinking, so
/// decrypted/plaintext artifacts (the temp DB dump and the decrypted archive produced during
/// restore) are not trivially recoverable from free space. Shared by <see cref="BackupService"/>
/// (temp staging directory) and <see cref="RestoreService"/> (plaintext DB dump + decrypted zip).
/// Not a hard guarantee on copy-on-write / wear-levelled storage, but matches the threat model
/// (casual forensic recovery of a just-deleted plaintext copy).
/// </summary>
public static class SecureWipe
{
    public static void DeleteFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            try { Overwrite(path); } catch { /* better gone without being wiped than still there */ }
            File.Delete(path);
        }
        catch { /* best-effort: never let cleanup failures surface */ }
    }

    public static void DeleteDirectory(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { Overwrite(f); } catch { /* best-effort per file */ }
            }
            Directory.Delete(dir, recursive: true);
        }
        catch { /* best-effort */ }
    }

    private static void Overwrite(string path)
    {
        var fi = new FileInfo(path);
        if (fi.Length == 0) return;
        // Shared: whoever is reading the file (an antivirus, the search index) must not keep it from being wiped.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var zero = new byte[(int)Math.Min(fi.Length, 65_536)];
        var remaining = fi.Length;
        while (remaining > 0)
        {
            var n = (int)Math.Min(zero.Length, remaining);
            fs.Write(zero, 0, n);
            remaining -= n;
        }
        fs.Flush(flushToDisk: true);
    }
}
