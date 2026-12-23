using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Security;
using Recordum.Core.Backup;

namespace Recordum.Data.Backup;

/// <summary>I backup automatici del computer: un file con la data nel nome, nella cartella scelta in Impostazioni o in quella
/// di serie. Quanti tenerne lo decide <see cref="BackupService"/>.</summary>
public sealed class FolderBackupDestination(
    IDbContextFactory<RecordumDbContext> dbFactory, IBackupStoragePaths paths, IClock clock) : IAutoBackupDestination
{
    /// <summary>La cartella scelta dall'utente; vuota = quella di serie.</summary>
    public const string FolderKey = "backup.auto.path";

    public async Task<AutoBackupPlace?> NextAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var path = await db.AppSettings.AsNoTracking()
            .Where(x => x.Key == FolderKey)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);

        var folder = string.IsNullOrWhiteSpace(path) ? paths.BackupsDirectory : path;
        var stamp = clock.UtcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        return new AutoBackupPlace(Path.Combine(folder, $"auto-{stamp}.recbak"), new BackupOptions(BackupKind.Auto));
    }
}
