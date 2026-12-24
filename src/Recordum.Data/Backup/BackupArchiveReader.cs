#pragma warning disable CA1822
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Recordum.Core.Backup;

namespace Recordum.Data.Backup;

public sealed class BackupArchiveReader
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private const string DatabaseEntry = "db/recordum.db";
    private const string AttachmentsPrefix = "attachments/";

    /// <summary>Quanto occuperà, una volta estratto. Chi ripristina lo confronta con lo spazio libero prima di scrivere (CR3: un archivio
    /// costruito per gonfiarsi si ferma lì); un tetto fisso rifiuterebbe i dati di chi ne ha tanti, dopo averli salvati senza
    /// dire niente. In double: le dimensioni le dichiara il file, e la somma di numeri enormi non deve tornare piccola.</summary>
    internal static (double Database, double Attachments) ReadSizes(string zipPath)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        return (zip.GetEntry(DatabaseEntry)?.Length ?? 0,
            zip.Entries.Where(e => e.FullName.StartsWith(AttachmentsPrefix, StringComparison.Ordinal)).Sum(e => (double)e.Length));
    }

    public async Task<BackupManifest> ReadManifestAsync(string zipPath, CancellationToken ct = default)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.GetEntry("manifest.json")
            ?? throw new RestoreException("invalid_format", "manifest.json missing");
        await using var s = entry.Open();
        using var sr = new StreamReader(s);
        var json = await sr.ReadToEndAsync(ct).ConfigureAwait(false);
        var manifest = JsonSerializer.Deserialize<BackupManifest>(json, Json)
            ?? throw new RestoreException("invalid_format", "manifest.json malformed");
        return manifest;
    }

    public async Task ExtractDbAsync(string zipPath, string destinationFile, CancellationToken ct = default)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var entry = zip.GetEntry(DatabaseEntry)
            ?? throw new RestoreException("invalid_format", "db/recordum.db missing");
        await using var src = entry.Open();
        await using var dst = File.Create(destinationFile);
        await src.CopyToAsync(dst, ct).ConfigureAwait(false);
    }

    public async Task ExtractAttachmentsAsync(string zipPath, string destinationDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationDir);
        var destinationRoot = Path.GetFullPath(destinationDir);
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            if (!entry.FullName.StartsWith(AttachmentsPrefix, StringComparison.Ordinal)) continue;
            if (entry.FullName.EndsWith('/')) continue;

            // Photos are organized as attachments/{noteId}/{id}.{ext} — preserve that relative
            // structure (needed for AttachmentService to find the file again after restore)
            // while still defeating zip-slip: reject any segment that isn't a plain name
            // (no "..", no rooted/drive segment), then verify the resolved path still lands
            // inside destinationRoot before writing anything.
            var relative = entry.FullName[AttachmentsPrefix.Length..];
            var segments = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0 || segments.Any(IsUnsafeSegment)) continue;

            var dst = Path.GetFullPath(Path.Combine([destinationRoot, .. segments]));
            if (!dst.StartsWith(destinationRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            await using var src = entry.Open();
            await using var fs = File.Create(dst);
            await src.CopyToAsync(fs, ct).ConfigureAwait(false);
        }
    }

    private static bool IsUnsafeSegment(string segment) =>
        segment is ".." or "." || segment.Contains(':') || segment.Contains('\\') || Path.IsPathRooted(segment);
}
