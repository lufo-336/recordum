using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Errors;
using Recordum.Data.Backup;
using Recordum.Data.Security;

namespace Recordum.Data.Maintenance;

/// <summary>
/// Porta il database allo schema di questa versione. Lavora su una copia, che prende il posto di quello vero solo quando è completa: un errore,
/// o l'app chiusa a metà, lo lasciano com'era. Una transazione sola non basterebbe, perché EF ne apre più d'una quando ricostruisce una
/// tabella. Il database di prima resta fra i backup.
/// <para>Se non manca niente, <c>MigrateAsync</c> non si chiama: EF scrive un lucchetto nel database a ogni chiamata, anche a vuoto, e lo
/// aspetta senza scadenza. Un processo ucciso in quel momento bloccava tutti gli avvii dopo (DSK-157).</para>
/// </summary>
/// <param name="freeSpace">Null = il disco vero. Solo le prove lo cambiano.</param>
public sealed partial class DatabaseUpdater(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IBackupStoragePaths paths,
    IClock clock,
    ILogger<DatabaseUpdater> logger,
    Func<string, long>? freeSpace = null)
{
    private const string WorkingPrefix = ".update-new-";
    private const string KeptPrefix = "pre-update-";
    private const int KeptCopies = 2;

    /// <summary>Se c'è un database di una versione precedente. Uno che non c'è ancora si crea, non si aggiorna.</summary>
    /// <exception cref="DatabaseUpdateException">I dati sono di una versione più recente, o di una di prova.</exception>
    public async Task<bool> IsNeededAsync(CancellationToken ct = default)
    {
        var (complete, schema) = await ReadAsync(paths.DatabasePath, ct).ConfigureAwait(false);
        return !complete && schema is not null;
    }

    /// <exception cref="DatabaseUpdateException">L'aggiornamento non è riuscito, o i dati sono di una versione più recente o di una di prova; il database
    /// è quello di prima.</exception>
    public async Task RunAsync(CancellationToken ct = default)
    {
        var live = paths.DatabasePath;
        var folder = Path.GetDirectoryName(live)!;
        DeleteWorkingFiles(folder);   // di un aggiornamento interrotto: la cartella dati è di un processo solo

        // La prima lettura dell'avvio: qui si scopre una chiave sbagliata, e qui SQLite rimette a posto ciò che un processo morto ha
        // lasciato a metà. Va fatta prima di copiare il file.
        var (complete, schema) = await ReadAsync(live, ct).ConfigureAwait(false);
        if (complete) return;
        if (schema is not null) LogUpdating(schema);

        var working = NewWorkingPath(folder);
        string? kept = null;
        var done = false;
        try
        {
            if (schema is null)
            {
                DatabaseFilePermissions.CreatePrivate(working);
            }
            else
            {
                CheckRoom(live, folder);
                CopyWhole(live, working);
            }

            await MigrateAsync(working, abandonedLock: schema is not null, ct).ConfigureAwait(false);
            Release(working);
            if (!(await ReadAsync(working, ct).ConfigureAwait(false)).Complete)   // riaperta da capo: è ciò che troverà l'avvio dopo
                throw new InvalidOperationException("The updated copy is still behind this version.");

            if (schema is not null) kept = Keep(live, folder, schema);
            Release(live);
            Release(working);
            File.Move(working, live, overwrite: true);   // un colpo solo: non c'è un momento senza database
            done = true;
        }
        catch (Exception ex) when (schema is not null && ex is not (OperationCanceledException or DatabaseUpdateException))
        {
            throw new DatabaseUpdateException(
                "The database could not be updated and was left as it was.", noSpace: RestoreService.IsDiskFull(ex), inner: ex);
        }
        finally
        {
            DeleteWorkingFiles(folder);
            if (!done && kept is not null) TryDelete(kept);   // un doppione del database che c'è: a ogni tentativo se ne aggiungerebbe uno
        }

        if (kept is null) return;
        LogUpdated(schema!);
        DeleteOlderCopies(kept);
    }

    private async Task<(bool Complete, string? Schema)> ReadAsync(string path, CancellationToken ct)
    {
        await using var db = await OpenAsync(path, ct).ConfigureAwait(false);
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        if (applied.Count == 0 && !await HasTablesAsync(db, path, ct).ConfigureAwait(false))
            return (false, null);

        var schema = await ReadSchemaAsync(db, ct).ConfigureAwait(false);
        if (SchemaVersionGuard.IsNewer(schema, DbSchemaVersion.OfThisBuild))
            throw new DatabaseUpdateException($"The data is at schema {schema}, newer than {DbSchemaVersion.OfThisBuild}.", isNewer: true);
        if (SchemaVersionGuard.IsTrial(schema))
            throw new DatabaseUpdateException($"The data is at schema {schema}, from a trial version.", isTrial: true, schema: schema);

        return known.IsSubsetOf(applied) ? (true, null) : (false, schema);
    }

    /// <summary>Una versione vecchia scriverebbe nei dati di una più nuova senza conoscere ciò che è cambiato (DSK-159). Decide lo schema che
    /// dichiarano, come per un backup: una migrazione che qui non c'è può solo aver cambiato nome. Se ci sono tabelle ma manca
    /// <c>app_settings</c>, il database non è nuovo e l'aggiornamento si fermerà sulla copia lasciando intatto l'originale.</summary>
    private static async Task<string> ReadSchemaAsync(RecordumDbContext db, CancellationToken ct)
    {
        try { return await DbSchemaVersion.ReadAsync(db, "0", ct).ConfigureAwait(false); }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1) { return "0"; }
    }

    /// <summary>Un database pieno ma senza la storia di EF non è nuovo: rifatto da capo, i dati andrebbero persi senza una copia. Le sole tabelle
    /// di EF, invece, le lascia un primo avvio interrotto.</summary>
    private static async Task<bool> HasTablesAsync(RecordumDbContext db, string path, CancellationToken ct)
    {
        if (new FileInfo(path) is not { Exists: true, Length: > 0 }) return false;   // aprirlo per guardarci dentro lo creerebbe
        return await db.Database
            .SqlQueryRaw<long>(@"SELECT count(*) AS ""Value"" FROM sqlite_master WHERE type = 'table' AND substr(name, 1, 4) <> '__EF'")
            .SingleAsync(ct).ConfigureAwait(false) > 0;
    }

    /// <summary>La copia di lavoro, quella che resta, e ciò che una migrazione può riscrivere.</summary>
    private void CheckRoom(string live, string folder)
    {
        Release(live);   // ciò che stava nel -wal entra nel file, e conta
        var needed = 3 * new FileInfo(live).Length;
        if ((freeSpace ?? RestoreService.FreeSpace)(folder) < needed)
            throw new DatabaseUpdateException("Not enough free space to update the database.", noSpace: true, needed);
    }

    private async Task MigrateAsync(string path, bool abandonedLock, CancellationToken ct)
    {
        await using var db = await OpenAsync(path, ct).ConfigureAwait(false);
        // La copia può portarsi dietro il lucchetto di un avvio interrotto. Su un file nuovo no, e toccarlo prima di EF gli toglierebbe il
        // modo di scrittura che EF dà ai database che crea.
        if (abandonedLock)
            await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"", ct).ConfigureAwait(false);
        await db.Database.MigrateAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Il contesto dell'app (chiave, funzioni dei trigger), che per la copia di lavoro guarda un altro file. Senza pool: chiuso il
    /// contesto, il file è libero.</summary>
    private async Task<RecordumDbContext> OpenAsync(string path, CancellationToken ct)
    {
        var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        if (path != paths.DatabasePath)
            db.Database.SetConnectionString(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        return db;
    }

    /// <summary>La data davanti: in ordine di nome sono in ordine di tempo.</summary>
    private string Keep(string live, string folder, string schema)
    {
        // Lo schema viene dal database, che può essere stato ripristinato da un file altrui: nel nome entrano solo cifre e punti.
        var version = string.Concat(schema.Where(c => char.IsAsciiDigit(c) || c == '.'));
        var stamp = clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(paths.BackupsDirectory);
        var kept = Path.Combine(paths.BackupsDirectory, $"{KeptPrefix}{stamp}-schema-{version}.db");
        var copy = NewWorkingPath(folder);
        CopyWhole(live, copy);
        File.Move(copy, kept, overwrite: true);
        return kept;
    }

    private static void CopyWhole(string from, string to)
    {
        Release(from);
        CopyToDisk(from, to);
    }

    /// <summary>Quando torna, la copia è sul disco e non solo nella memoria del sistema.</summary>
    internal static void CopyToDisk(string from, string to, bool overwrite = false)
    {
        File.Copy(from, to, overwrite);
        using var file = new FileStream(to, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        file.Flush(flushToDisk: true);
    }

    /// <summary>Un <c>-journal</c> o un <c>-wal</c> con qualcosa dentro è un pezzo del database: copiare o spostare il file da solo lo
    /// romperebbe. Chiuse le connessioni SQLite lo toglie; se resta, qualcun altro tiene aperto il database.</summary>
    internal static void Release(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var side in new[] { path + "-journal", path + "-wal" })
            if (new FileInfo(side) is { Exists: true, Length: > 0 })
                throw new IOException($"{Path.GetFileName(side)} is still in use.");
    }

    private static string NewWorkingPath(string folder) => Path.Combine(folder, $"{WorkingPrefix}{Guid.NewGuid():N}.db");

    private void DeleteWorkingFiles(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, WorkingPrefix + "*")) TryDelete(file);
    }

    /// <summary>Quella appena fatta resta anche se l'orologio è tornato indietro.</summary>
    private void DeleteOlderCopies(string kept)
    {
        var others = Directory.EnumerateFiles(paths.BackupsDirectory, KeptPrefix + "*.db")
            .Where(file => Path.GetFileName(file) != Path.GetFileName(kept))
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal);
        foreach (var file in others.Skip(KeptCopies - 1)) TryDelete(file);
    }

    private void TryDelete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogNotDeleted(ex, Path.GetFileName(file)); }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Updating the database from schema {Schema}")]
    private partial void LogUpdating(string schema);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Database updated from schema {Schema}")]
    private partial void LogUpdated(string schema);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Could not delete {File}")]
    private partial void LogNotDeleted(Exception ex, string file);
}
