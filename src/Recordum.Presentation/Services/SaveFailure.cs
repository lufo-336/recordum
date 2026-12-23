using Microsoft.Data.Sqlite;
using Recordum.Presentation.Resources;

namespace Recordum.Presentation.Services;

/// <summary>Perché un salvataggio non è riuscito, a parole, quando chi usa l'app può farci qualcosa.</summary>
public static class SaveFailure
{
    /// <summary>La causa, o null se non dice niente di utile: il testo di un'eccezione è in inglese e parla di codice.</summary>
    public static string? Cause(Exception failure)
    {
        for (var ex = failure; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqliteException { SqliteErrorCode: 13 } || IsDiskFull(ex)) return Strings.Save_Error_DiskFull;
            if (ex is SqliteException { SqliteErrorCode: 5 or 6 }) return Strings.Backup_Errors_DbBusy;
        }
        return null;
    }

    /// <summary>ENOSPC su Unix; ERROR_DISK_FULL ed ERROR_HANDLE_DISK_FULL su Windows.</summary>
    public static bool IsDiskFull(Exception error) =>
        error is IOException { HResult: 28 or unchecked((int)0x80070070) or unchecked((int)0x80070027) };
}
