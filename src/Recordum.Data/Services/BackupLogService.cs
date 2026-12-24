using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;

namespace Recordum.Data.Services;

/// <summary>La cronologia dei backup. Un contesto per ogni chiamata, non quello dello scope: un backup dura secondi e finisce anche
/// se la pagina che l'ha avviato si è già chiusa.</summary>
public sealed class BackupLogService(IDbContextFactory<RecordumDbContext> dbFactory) : IBackupLogService
{
    public async Task RecordAsync(BackupLog row, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Id == Guid.Empty) row.Id = Guid.NewGuid();
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        db.BackupLogs.Add(row);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BackupLog>> ListAsync(int take = 50, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.BackupLogs.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Take(take)
            .ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<BackupLog?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await db.BackupLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.BackupLogs.Where(x => x.Id == id).ExecuteDeleteAsync(ct).ConfigureAwait(false);
    }
}
