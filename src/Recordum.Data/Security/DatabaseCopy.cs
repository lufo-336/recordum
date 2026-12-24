using Microsoft.Data.Sqlite;
using Recordum.Core.Abstractions.Security;
using SQLitePCL;

namespace Recordum.Data.Security;

/// <summary>
/// Copie intere del database che cambiano la cifratura: in chiaro per un backup, con la chiave di questo dispositivo per un ripristino.
/// <para><c>VACUUM INTO</c> scrive una pagina alla volta e riceve la chiave della copia nell'indirizzo del file. <c>PRAGMA rekey</c>, che
/// lavora sul posto, fra «in chiaro» e «cifrato» deve rifare ogni pagina e tiene il database intero in memoria: 930 MiB per
/// ripristinarne 412 (misure in <c>docs/superpowers/plans/2026-12-24-backup-a-blocchi.md</c>).</para>
/// <para>SQLite lavora sul thread che lo chiama, quindi qui si passa a un altro: la finestra resta viva.</para>
/// </summary>
internal static class DatabaseCopy
{
    /// <summary>Copia in chiaro, in <paramref name="target"/>, il database cifrato con <paramref name="key"/>.</summary>
    internal static Task DecryptAsync(string source, KeyMaterial key, string target, CancellationToken ct) => Task.Run(
        () =>
        {
            using var connection = SqlCipherConnectionFactory.Open(source, key);
            CopyInto(connection, target, CipherPragmas.PlainAddress);
        },
        ct);

    /// <summary>Copia in <paramref name="target"/>, cifrato con <paramref name="key"/>, il database in chiaro già aperto. Quando torna, la
    /// copia si apre come la apre l'app ed è scritta sul disco: può prendere il posto di quella viva.</summary>
    internal static Task EncryptAsync(SqliteConnection source, string target, KeyMaterial key, CancellationToken ct) => Task.Run(
        () =>
        {
            CopyInto(source, target, CipherPragmas.KeyedAddress(key));
            EnsureOpens(target, key);
            using var file = new FileStream(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            file.Flush(flushToDisk: true);
        },
        ct);

    /// <summary>Un nome di cifrario sbagliato nell'indirizzo non è un errore per SQLite: il file nasce in un altro formato, e lo si
    /// scoprirebbe al prossimo avvio, coi dati di prima già cancellati.</summary>
    internal static void EnsureOpens(string path, KeyMaterial key)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = CipherPragmas.Key(key);
        command.ExecuteNonQuery();
        // In un comando a parte: i PRAGMA della chiave rispondono con una riga, e una lettura in coda a loro non verrebbe eseguita.
        command.CommandText = "SELECT count(*) FROM sqlite_master";
        command.ExecuteScalar();
    }

    private static void CopyInto(SqliteConnection source, string target, string parameters)
    {
        try
        {
            using var vacuum = source.CreateCommand();
            vacuum.CommandText = "VACUUM INTO @target";
            vacuum.Parameters.AddWithValue("@target", Address(target, parameters));
            vacuum.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            // Se la destinazione non si apre, SQLite ne scrive l'indirizzo nel messaggio, e nell'indirizzo c'è la chiave. Di
            // quell'errore passano solo i codici: né il testo né l'eccezione come causa.
            throw new SqliteException(
                $"SQLite Error {ex.SqliteErrorCode}: '{raw.sqlite3_errstr(ex.SqliteErrorCode).utf8_to_string()}'.",
                ex.SqliteErrorCode, ex.SqliteExtendedErrorCode);
        }
    }

    /// <summary>Il percorso come lo vuole SQLite in un indirizzo: <c>file:///C:/…</c>, <c>file:///home/…</c>, <c>file:////server/…</c>, con
    /// spazi, <c>%</c>, <c>#</c>, <c>?</c> e accenti codificati.</summary>
    private static string Address(string path, string parameters)
    {
        var full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows()) full = full.Replace('\\', '/');   // altrove la barra rovescia è una lettera del nome
        if (!full.StartsWith('/')) full = "/" + full;
        return $"file://{string.Join('/', full.Split('/').Select(Uri.EscapeDataString))}?{parameters}";
    }
}
