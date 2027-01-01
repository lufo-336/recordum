using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;
using Recordum.Data.Interceptors;
using Recordum.Data.Security;
using Recordum.Data.Sync;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Backup;

public sealed class RestoreService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IDbKeyProvider keyProvider,
    IBackupStoragePaths paths,
    IBackupCipher cipher,
    BackupArchiveReader reader,
    IBackupService backupService,
    IPluginManager plugins,
    IClock clock,
    DatabaseGate gate,
    TimeSpan? quiesceTimeout = null,
    DeviceIdentity? deviceIdentity = null,
    Func<string, long>? freeSpace = null) : IRestoreService
{
    /// <summary>Quanto il restore aspetta che gli altri utenti del database chiudano le connessioni (F2c-2).</summary>
    public static readonly TimeSpan DefaultQuiesceTimeout = TimeSpan.FromSeconds(10);

    private const string SchemaVersionKey = "schema_version";
    private static readonly string[] SyncTablesToClear = ["sync_meta", "sync_base"];

    private readonly record struct LocalSettingRow(string Key, string Value, string UpdatedAt, long UpdatedAtMs);

    public async Task<RestorePreview> PreviewAsync(string sourcePath, string passphrase, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        if (!File.Exists(sourcePath))
            throw new RestoreException("unreadable", $"Backup file not found: {sourcePath}");

        Directory.CreateDirectory(paths.TempDirectory);   // può mancare se qualcuno l'ha svuotata ad app aperta
        EnsureSpace(new FileInfo(sourcePath).Length);     // l'archivio in chiaro è grande quanto il file
        var tempZip = Path.Combine(paths.TempDirectory, $"recordum-rs-{Guid.NewGuid():N}.zip");
        try
        {
            await using (var src = File.OpenRead(sourcePath))
            await using (var dst = File.Create(tempZip))
                await cipher.DecryptAsync(src, dst, passphrase, ct).ConfigureAwait(false);

            var manifest = await reader.ReadManifestAsync(tempZip, ct).ConfigureAwait(false);

            EnsureRestorable(manifest.SchemaVersion, manifest.AppVersion);

            var activated = plugins.ListActivatedManifests().Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
            var inactive = manifest.Plugins
                .Where(p => !activated.Contains(p.PluginId))
                .Select(p => p.PluginId)
                .ToArray();

            // Già qui: chi non ha posto lo sa prima di confermare, e prima della copia di sicurezza.
            EnsureSpaceToExtract(tempZip);
            return new RestorePreview(manifest, inactive);
        }
        catch (Exception ex) when (IsDiskFull(ex)) { throw new RestoreException("no_space", ex.Message); }
        finally
        {
            SecureWipe.DeleteFile(tempZip);
        }
    }

    public async Task<RestoreResult> RestoreAsync(string sourcePath, string passphrase, RestoreOptions options, CancellationToken ct = default)
    {
        var preview = await PreviewAsync(sourcePath, passphrase, ct).ConfigureAwait(false);

        // 1. Safety snapshot
        if (!options.SkipSafetySnapshot)
        {
            var snapshotPath = PreRestoreSnapshots.NextPath(paths.BackupsDirectory, clock.UtcNow);
            try
            {
                await backupService.CreateAsync(snapshotPath, passphrase, new BackupOptions(BackupKind.PreRestore), ct)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                throw new RestoreException(IsDiskFull(ex) ? "no_space" : "safety_snapshot_failed", ex.Message);
            }
        }

        // Spec §8.4: prima dello staging leggiamo le impostazioni locali del dispositivo (esclusa schema_version,
        // che descrive il file ripristinato): il telefono che ripristina il backup del computer tiene la sua
        // Home Compatta e non si collega alla cartella dell'unione del computer.
        var localSettings = await ReadLocalSettingsAsync(ct).ConfigureAwait(false);

        // 2. Decrypt + extract into a STAGING area, re-encrypt there, then swap atomically (CR1).
        //    The live DB and attachments are not touched until both new copies are fully built, so staging runs with
        //    the gate open: the gate is closed only for the swap (F2c-2).
        Directory.CreateDirectory(paths.TempDirectory);
        var tempZip = Path.Combine(paths.TempDirectory, $"recordum-rs-{Guid.NewGuid():N}.zip");
        var tempPlainDb = Path.Combine(paths.TempDirectory, $"recordum-rs-{Guid.NewGuid():N}.db");
        var dbPath = paths.DatabasePath;
        var attachDir = paths.AttachmentsDirectory;
        // Stage NEXT TO the targets so the final move is an atomic same-volume rename.
        var stagedDb = Path.Combine(Path.GetDirectoryName(dbPath)!, $".restore-new-{Guid.NewGuid():N}.db");
        var stagedAttach = Path.Combine(
            Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(attachDir))!,
            $".restore-new-attach-{Guid.NewGuid():N}");
        try
        {
            await using (var src = File.OpenRead(sourcePath))
            await using (var dst = File.Create(tempZip))
                await cipher.DecryptAsync(src, dst, passphrase, ct).ConfigureAwait(false);

            EnsureSpaceToExtract(tempZip);
            await reader.ExtractDbAsync(tempZip, tempPlainDb, ct).ConfigureAwait(false);
            // Il manifest può dire una cosa e il database un'altra, e al posto dei dati di adesso va il database.
            EnsureRestorable(await ReadSchemaAsync(tempPlainDb, ct).ConfigureAwait(false), preview.Manifest.AppVersion);
            await reader.ExtractAttachmentsAsync(tempZip, stagedAttach, ct).ConfigureAwait(false);
            SecureWipe.DeleteFile(tempZip);   // subito: fra poco serve lo spazio per la copia cifrata

            // Encrypt the plain DB into the staging file (NOT over the live DB).
            using (var key = await keyProvider.GetKeyAsync(ct).ConfigureAwait(false))
                await EncryptDbAsync(tempPlainDb, stagedDb, key, localSettings, clock, ct).ConfigureAwait(false);
            SecureWipe.DeleteFile(tempPlainDb);   // before waiting for the others: nothing in the clear is needed any more

            // 3. Close the gate: no other user of the DB (auto-backup tick, UI queries) holds the file or writes into
            //    the wrong copy. Then drain the pool, whose idle connections still hold the file open.
            DatabaseGate.Quiescence quiet;
            try { quiet = await gate.QuiesceAsync(quiesceTimeout ?? DefaultQuiesceTimeout, ct).ConfigureAwait(false); }
            catch (TimeoutException) { throw new RestoreException("busy", "Another part of Recordum kept the database open."); }
            using (quiet)
            {
                SqliteConnection.ClearAllPools();
                EnsureNoLiveSidecars(dbPath);

                // 4. Commit: swap staged → live (CR1).
                try { CommitSwap(dbPath, stagedDb, attachDir, stagedAttach); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    throw new RestoreException("swap_failed", ex.Message);
                }
                // F2c-3: the restored file keeps the source's mode; bring it back to 0600 now, not at the next start.
                DatabaseFilePermissions.Realign(dbPath);
                deviceIdentity?.Invalidate();
                // Success: the DB was replaced and the app exits; until then nobody opens it.
                quiet.KeepClosed();
            }
        }
        catch (Exception ex) when (IsDiskFull(ex)) { throw new RestoreException("no_space", ex.Message); }
        finally
        {
            // Still here only if staging or the swap failed: the live DB/attachments are intact, and the pre-restore snapshot
            // remains as the ultimate safety net.
            try { if (File.Exists(stagedDb)) File.Delete(stagedDb); } catch { }
            // CR4: these hold the user's data in the CLEAR — shred, don't just unlink.
            SecureWipe.DeleteDirectory(stagedAttach);
            SecureWipe.DeleteFile(tempPlainDb);
            SecureWipe.DeleteFile(tempZip);
        }

        // 5. Plugin reconciliation
        var activated = plugins.ListActivatedManifests().Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var unavailable = preview.Manifest.Plugins
            .Where(p => !activated.Contains(p.PluginId))
            .Select(p => p.PluginId)
            .ToArray();
        return new RestoreResult(unavailable);
    }

    /// <summary>Solo i dati che questa versione sa aprire. Chi non dice il suo schema è di una versione di prova: le prime non lo scrivevano.</summary>
    private static void EnsureRestorable(string? schema, string appVersion)
    {
        if (SchemaVersionGuard.IsNewer(schema, DbSchemaVersion.OfThisBuild))
            throw new RestoreException("incompatible_schema",
                $"Backup was created by Recordum {appVersion} (schema {schema}). Update Recordum to restore it.");
        if (SchemaVersionGuard.IsNewer(SchemaVersionGuard.FirstSupported, schema))
            throw new RestoreException("trial_schema", $"Backup was created by a trial version, Recordum {appVersion} (schema {schema}).");
    }

    private static async Task<string?> ReadSchemaAsync(string plainDatabase, CancellationToken ct)
    {
        await using var connection = new SqliteConnection($"Data Source={plainDatabase};Mode=ReadOnly;Pooling=False");
        await connection.OpenAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"value\" FROM \"app_settings\" WHERE \"key\" = 'schema_version'";
        try { return await command.ExecuteScalarAsync(ct).ConfigureAwait(false) as string; }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1) { return null; }   // la tabella non c'è
    }

    private static async Task EncryptDbAsync(
        string plainSourcePath,
        string destinationPath,
        KeyMaterial key,
        IReadOnlyList<LocalSettingRow> localSettings,
        IClock clock,
        CancellationToken ct)
    {
        // The plaintext dump never leaves TempDirectory: what goes next to the live database is already encrypted. The few rows
        // changed here keep their journal in memory, or their plaintext would be written to disk and deleted without SecureWipe.
        await using var conn = new SqliteConnection($"Data Source={plainSourcePath};Pooling=False");
        await conn.OpenAsync(ct).ConfigureAwait(false);
        await using (var mem = conn.CreateCommand())
        {
            mem.CommandText = "PRAGMA journal_mode = MEMORY;";
            await mem.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }
        // Spec §8.4-bis: sul database ripristinato si azzerano identità e base dell'unione prima che diventi vivo.
        await ClearSyncIdentityAndBaseAsync(conn).ConfigureAwait(false);
        // Spec §8.4: rimettiamo le impostazioni locali del dispositivo prima di cifrare. I trigger trg_sync_* di
        // app_settings chiamano le funzioni dell'unione: SQLite le risolve quando prepara il trigger, anche se la
        // condizione sulle chiavi che viaggiano poi lo salta. Senza, ogni scrittura risponde "no such function".
        SyncConnectionInterceptor.Register(conn, clock);
        await ReplaceLocalSettingsAsync(conn, localSettings).ConfigureAwait(false);
        await DatabaseCopy.EncryptAsync(conn, destinationPath, key, ct).ConfigureAwait(false);
    }

    /// <summary>Se c'è posto per quello che sta per uscire dall'archivio. Meglio saperlo adesso che dopo aver riempito il disco (su un
    /// telefono, anche alle altre app).</summary>
    private void EnsureSpaceToExtract(string zipPath)
    {
        var (database, attachments) = BackupArchiveReader.ReadSizes(zipPath);
        // Prima quello che esce dall'archivio; poi, tolto l'archivio, anche la copia cifrata del database (80 byte in più per pagina).
        EnsureSpace(Math.Max(database + attachments, 2.05 * database + attachments - new FileInfo(zipPath).Length));
    }

    private void EnsureSpace(double needed)
    {
        if ((freeSpace ?? FreeSpace)(paths.TempDirectory) < needed)
            throw new RestoreException("no_space", "Not enough free space to open the backup.");
    }

    /// <summary>Lo spazio libero dove sta la cartella. Se il sistema non risponde (una cartella di rete) non si ferma nessuno.</summary>
    internal static long FreeSpace(string directory)
    {
        try { return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(Path.GetFullPath(directory))! : directory).AvailableFreeSpace; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or OverflowException) { return long.MaxValue; }
    }

    internal static bool IsDiskFull(Exception ex) => ex switch
    {
        IOException io => io.HResult is unchecked((int)0x80070070) /* ERROR_DISK_FULL */
            or unchecked((int)0x80070027) /* ERROR_HANDLE_DISK_FULL */ or 28 /* ENOSPC */,
        SqliteException sqlite => sqlite.SqliteErrorCode == 13 /* SQLITE_FULL */,
        _ => false,
    };

    private static bool IsBackupOwnedSettingKey(string key) =>
        key == SchemaVersionKey || SyncCatalog.TravellingSettingKeys.Contains(key);

    private async Task<List<LocalSettingRow>> ReadLocalSettingsAsync(CancellationToken ct)
    {
        // Leggiamo updated_at come testo grezzo per riscriverlo identico senza passare dal formato DateTime.
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        try
        {
            var conn = db.Database.GetDbConnection();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT \"key\", \"value\", \"updated_at\", \"updated_at_ms\" FROM \"app_settings\"";
            List<LocalSettingRow> rows = [];
            await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            while (await r.ReadAsync(ct).ConfigureAwait(false))
            {
                var key = r.GetString(0);
                if (IsBackupOwnedSettingKey(key))
                    continue;
                rows.Add(new LocalSettingRow(key, r.GetString(1), r.GetString(2), r.GetInt64(3)));
            }
            return rows;
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task ReplaceLocalSettingsAsync(SqliteConnection conn, IReadOnlyList<LocalSettingRow> local)
    {
        var hasAppSettings = false;
        var hasUpdatedAtMs = false;
        await using (var info = conn.CreateCommand())
        {
            info.CommandText = "PRAGMA table_info(\"app_settings\")";
            await using var r = await info.ExecuteReaderAsync().ConfigureAwait(false);
            while (await r.ReadAsync().ConfigureAwait(false))
            {
                hasAppSettings = true;
                if (string.Equals(r.GetString(1), "updated_at_ms", StringComparison.OrdinalIgnoreCase))
                    hasUpdatedAtMs = true;
            }
        }
        if (!hasAppSettings)
            return;

        // I trigger trg_sync_* di app_settings agiscono solo sulle chiavi che viaggiano: qui si toccano solo chiavi locali,
        // nessuna lapide e nessun updated_at_ms cambiato (le funzioni le ha registrate il chiamante).
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync().ConfigureAwait(false);

        List<string> keysToDelete = [];
        await using (var select = conn.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = "SELECT \"key\" FROM \"app_settings\"";
            await using var r = await select.ExecuteReaderAsync().ConfigureAwait(false);
            while (await r.ReadAsync().ConfigureAwait(false))
            {
                var key = r.GetString(0);
                if (!IsBackupOwnedSettingKey(key))
                    keysToDelete.Add(key);
            }
        }

        if (keysToDelete.Count > 0)
        {
            await using var del = conn.CreateCommand();
            del.Transaction = tx;
            del.CommandText = "DELETE FROM \"app_settings\" WHERE \"key\" = @key";
            var keyParam = del.Parameters.Add("@key", SqliteType.Text);
            foreach (var key in keysToDelete)
            {
                keyParam.Value = key;
                await del.ExecuteNonQueryAsync().ConfigureAwait(false);
            }
        }

        if (local.Count > 0)
        {
            await using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            if (hasUpdatedAtMs)
                ins.CommandText = "INSERT INTO \"app_settings\" (\"key\", \"value\", \"updated_at\", \"updated_at_ms\") VALUES (@key, @value, @updated_at, @updated_at_ms)";
            else
                ins.CommandText = "INSERT INTO \"app_settings\" (\"key\", \"value\", \"updated_at\") VALUES (@key, @value, @updated_at)";

            var keyParam = ins.Parameters.Add("@key", SqliteType.Text);
            var valueParam = ins.Parameters.Add("@value", SqliteType.Text);
            var updatedAtParam = ins.Parameters.Add("@updated_at", SqliteType.Text);
            var updatedAtMsParam = hasUpdatedAtMs ? ins.Parameters.Add("@updated_at_ms", SqliteType.Integer) : null;
            foreach (var row in local)
            {
                keyParam.Value = row.Key;
                valueParam.Value = row.Value;
                updatedAtParam.Value = row.UpdatedAt;
                if (updatedAtMsParam is not null)
                    updatedAtMsParam.Value = row.UpdatedAtMs;
                await ins.ExecuteNonQueryAsync().ConfigureAwait(false);
            }
        }

        await tx.CommitAsync().ConfigureAwait(false);
    }

    private static async Task ClearSyncIdentityAndBaseAsync(SqliteConnection conn)
    {
        foreach (var table in SyncTablesToClear)
        {
            await using var check = conn.CreateCommand();
            check.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = @name";
            check.Parameters.AddWithValue("@name", table);
            if (await check.ExecuteScalarAsync() is null)
                continue;

#pragma warning disable CA2100 // literal table names from fixed two-element array
            await using var del = conn.CreateCommand();
            del.CommandText = $"DELETE FROM \"{table}\"";
            await del.ExecuteNonQueryAsync();
#pragma warning restore CA2100
        }
    }

    private static void EnsureNoLiveSidecars(string dbPath)
    {
        CheckSidecar(dbPath + "-journal");
        CheckSidecar(dbPath + "-wal");
        DeleteEmptySidecar(dbPath + "-journal");
        DeleteEmptySidecar(dbPath + "-wal");
        DeleteEmptySidecar(dbPath + "-shm");

        static void CheckSidecar(string side)
        {
            if (new FileInfo(side) is { Exists: true, Length: > 0 })
                throw new RestoreException("busy", $"{Path.GetFileName(side)} is still in use.");
        }

        static void DeleteEmptySidecar(string side)
        {
            try { if (File.Exists(side)) File.Delete(side); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Mette i file preparati al posto di quelli vivi (CR1). Il database per ultimo e con una rinomina sola: non c'è un momento in cui
    /// manca, e un processo ucciso in qualunque punto lascia o i dati di prima o quelli nuovi, mai una cartella senza database (DSK-158).
    /// Se qualcosa non riesce, tutto torna dov'era.</summary>
    internal static void CommitSwap(string dbPath, string stagedDb, string attachDir, string stagedAttach)
    {
        var attachOld = Path.TrimEndingDirectorySeparator(attachDir) + ".old";
        var movedAside = false;
        var movedIn = false;
        try
        {
            if (Directory.Exists(attachDir))
            {
                if (Directory.Exists(attachOld)) SecureWipe.DeleteDirectory(attachOld);
                Directory.Move(attachDir, attachOld);
                movedAside = true;
            }
            Directory.Move(stagedAttach, attachDir);
            movedIn = true;
            File.Move(stagedDb, dbPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (movedIn) Directory.Move(attachDir, stagedAttach);   // sono in chiaro: il chiamante distrugge quella cartella
                if (movedAside) Directory.Move(attachOld, attachDir);
            }
            catch { /* best-effort: the pre-restore snapshot is the backstop */ }
            throw;
        }

        if (movedAside) SecureWipe.DeleteDirectory(attachOld);
    }
}
