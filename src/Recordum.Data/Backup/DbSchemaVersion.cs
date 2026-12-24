using Microsoft.EntityFrameworkCore;
using Recordum.Data.SeedData;

namespace Recordum.Data.Backup;

/// <summary>Reads the real schema_version AppSetting; the fallback covers pre-seed DBs only.</summary>
internal static class DbSchemaVersion
{
    /// <summary>Lo schema a cui arrivano le migrazioni di questa versione.</summary>
    public static string OfThisBuild { get; } = AppSettingSeed.All.Single(s => s.Key == "schema_version").Value;

    public static async Task<string> ReadAsync(RecordumDbContext db, string fallback, CancellationToken ct)
    {
        var v = await db.AppSettings.AsNoTracking()
            .Where(a => a.Key == "schema_version").Select(a => a.Value)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(v) ? fallback : v;
    }
}
