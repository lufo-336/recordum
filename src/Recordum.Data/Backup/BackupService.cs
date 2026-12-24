using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Backup;
using Recordum.Core.Models;
using Recordum.Data.Interceptors;
using Recordum.Data.Security;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Backup;

// All constructor parameters are used: dbFactory→BuildManifestAsync/ApplyRetentionAsync; keyProvider→DumpDbAsync
public sealed class BackupService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IDbKeyProvider keyProvider,
    IBackupStoragePaths paths,
    IBackupCipher cipher,
    BackupArchiveWriter writer,
    IBackupLogService log,
    IPluginManager plugins,
    IClock clock,
    DatabaseGate gate,
    string appVersion) : IBackupService
{
    // Fallback only; the real value is read from AppSettings at manifest-build time (see
    // DbSchemaVersion). Keep this aligned with AppSettingSeed's schema_version so it never drifts
    // stale relative to the actual current schema (same class of issue as CR8).
    private const string FallbackSchemaVersion = "2.15";

    public async Task<BackupResult> CreateAsync(string destinationPath, string passphrase, BackupOptions options, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);

        var parent = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

        var tempDir = Path.Combine(paths.TempDirectory, $"recordum-bk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var tempDb = Path.Combine(tempDir, "recordum.db");
        var tempAttachments = Path.Combine(tempDir, "attachments");
        Directory.CreateDirectory(tempAttachments);
        var tempZip = Path.Combine(tempDir, "inner.zip");
        // Written next to the destination and moved over it only when complete: the destination may be the user's previous
        // backup ("Replace?" "Yes"), and a run that fails halfway must not cost them the good copy.
        var partial = destinationPath + ".part";
        var placed = false;

        try
        {
            // Both copies read the user's files directly: the permit keeps a restore from swapping them halfway through.
            using (await gate.EnterAsync(ct).ConfigureAwait(false))
            {
                // 1. Plain DB dump
                await DumpDbAsync(tempDb, ct).ConfigureAwait(false);

                // 2. Copy attachments (recursive: photos live under attachments/{noteId}/{id}.{ext} —
                // a flat top-level-only copy would silently drop every attachment, since none of them
                // sit directly in AttachmentsDirectory itself).
                if (Directory.Exists(paths.AttachmentsDirectory))
                {
                    foreach (var f in Directory.EnumerateFiles(paths.AttachmentsDirectory, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(paths.AttachmentsDirectory, f);
                        var dest = Path.Combine(tempAttachments, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        File.Copy(f, dest, overwrite: true);
                    }
                }
            }

            // 3. Build manifest
            var manifest = await BuildManifestAsync(options.Kind, ct).ConfigureAwait(false);

            // 4. Stream-zip
            await using (var zfs = File.Create(tempZip))
                await writer.WriteAsync(zfs, manifest, tempDb, tempAttachments, ct).ConfigureAwait(false);
            // Everything is in the archive now: the plaintext goes at once, not at the end. On large data that is one whole copy
            // less on the disk while the backup is being written.
            SecureWipe.DeleteFile(tempDb);
            SecureWipe.DeleteDirectory(tempAttachments);

            // 5. Encrypt the envelope, then put it in place. It reaches the disk before it replaces the previous backup: a
            //    power cut must leave the old one or the new one, never an empty file.
            await using (var src = File.OpenRead(tempZip))
            await using (var dst = File.Create(partial))
            {
                await cipher.EncryptAsync(src, dst, passphrase, ct).ConfigureAwait(false);
                dst.Flush(flushToDisk: true);
            }
            SecureWipe.DeleteFile(tempZip);   // before the delivery: on the phone that is an upload, and it takes minutes
            File.Move(partial, destinationPath, overwrite: true);
            placed = true;

            // 6. Consegna (telefono: copia nel documento scelto) PRIMA dello storico: una consegna fallita non deve
            //    lasciare una riga che dice "fatto" senza il file. La dimensione si legge prima: la consegna puo'
            //    cancellare la copia.
            var sizeBytes = new FileInfo(destinationPath).Length;
            if (options.DeliverAsync is { } deliver)
                await deliver(ct).ConfigureAwait(false);

            // 7. Log row
            var id = Guid.NewGuid();
            var row = new BackupLog
            {
                Id = id,
                CreatedAt = clock.UtcNow.UtcDateTime,
                Kind = options.Kind.ToString(),
                Path = options.LoggedPath ?? destinationPath,
                SizeBytes = sizeBytes,
                SchemaVersion = manifest.SchemaVersion,
                AppVersion = manifest.AppVersion,
            };
            await log.RecordAsync(row, ct).ConfigureAwait(false);
            if (options.Kind == BackupKind.Auto && options.LoggedPath is not null)
                await RemoveOlderCopiesAsync(id, row.Path, ct).ConfigureAwait(false);

            // 8. Retention for Auto
            if (options.Kind == BackupKind.Auto)
                await ApplyRetentionAsync(ct).ConfigureAwait(false);

            return new BackupResult(id, destinationPath, row.SizeBytes, manifest);
        }
        catch (Exception ex) when (ex is not BackupException)
        {
            TryDelete(partial);
            // Una copia da consegnare non e' un backup dell'utente: se la consegna fallisce non deve restare. Quello che c'era
            // prima di scriverla, invece, non e' nostro.
            if (placed && options.DeliverAsync is not null) TryDelete(destinationPath);
            throw;
        }
        finally
        {
            ShredDirectory(tempDir);
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // resta un file di troppo, non un dato di meno
    }

    private async Task DumpDbAsync(string targetPath, CancellationToken ct)
    {
        using var key = await keyProvider.GetKeyAsync(ct).ConfigureAwait(false);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await DatabaseCopy.DecryptAsync(paths.DatabasePath, key, targetPath, ct).ConfigureAwait(false);
                return;
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 5 /* SQLITE_BUSY */ && attempt < 2)
            {
                if (File.Exists(targetPath)) File.Delete(targetPath);
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 5)
            {
                throw new BackupException("db_busy_retry_later", ex.Message);
            }
        }
    }

    private async Task<BackupManifest> BuildManifestAsync(BackupKind kind, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var habits = await db.HabitNodes.IgnoreQueryFilters()
            .CountAsync(x => x.NodeType == Core.Enums.NodeType.Habit && x.DeletedAt == null, ct).ConfigureAwait(false);
        var completions = await db.Completions.CountAsync(ct).ConfigureAwait(false);
        var notes = await db.Notes.CountAsync(ct).ConfigureAwait(false);
        var attachments = await db.Attachments.CountAsync(ct).ConfigureAwait(false);

        var pluginSnapshots = plugins.ListActivatedManifests()
            .Select(m => new PluginManifestSnapshot(m.Id, m.Version, true, false))
            .ToArray();

        var schemaVersion = await DbSchemaVersion.ReadAsync(db, FallbackSchemaVersion, ct).ConfigureAwait(false);
        return new BackupManifest(
            SchemaVersion: schemaVersion,
            AppVersion: appVersion,
            CreatedAtUtc: clock.UtcNow.UtcDateTime,
            Kind: kind,
            SizeBytesUncompressed: 0,
            Counts: new BackupCounts(habits, completions, notes, attachments),
            Plugins: pluginSnapshots,
            Permissions: new PermissionState(new Dictionary<string, IReadOnlyList<string>>()));
    }

    private async Task RemoveOlderCopiesAsync(Guid keepId, string path, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var olderIds = await db.BackupLogs.AsNoTracking()
            .Where(x => x.Kind == "Auto" && x.Path == path && x.Id != keepId)
            .Select(x => x.Id)
            .ToListAsync(ct).ConfigureAwait(false);

        foreach (var oldId in olderIds)
            await log.DeleteAsync(oldId, ct).ConfigureAwait(false);
    }

    private async Task ApplyRetentionAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var retention = await db.AppSettings.AsNoTracking()
            .Where(x => x.Key == "backup.auto.retention_count")
            .Select(x => x.Value).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (!int.TryParse(retention, out var count) || count <= 0) return;

        var autos = await db.BackupLogs.AsNoTracking()
            .Where(x => x.Kind == "Auto")
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(ct).ConfigureAwait(false);

        foreach (var stale in autos.Skip(count))
        {
            try { if (File.Exists(stale.Path)) File.Delete(stale.Path); } catch { }
            await log.DeleteAsync(stale.Id, ct).ConfigureAwait(false);
        }
    }

    // Secure-wipe shared with RestoreService (see SecureWipe).
    private static void ShredDirectory(string dir) => SecureWipe.DeleteDirectory(dir);
}
