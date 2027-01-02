using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Time;

namespace Recordum.Data.Services.Queries;

public sealed class HourlyDistributionQueryService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IResetTimeResolver resetTimes) : IHourlyDistributionQueryService
{
    public async ValueTask<IReadOnlyList<int>> GetHourlyAsync(
        Guid habitNodeId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var buckets = new int[24];
        foreach (var minute in await GetMinutesOfDayAsync(habitNodeId, fromDate, toDate, ct).ConfigureAwait(false))
            buckets[minute / 60]++;
        return buckets;
    }

    public async ValueTask<IReadOnlyList<int>> GetMinutesOfDayAsync(
        Guid habitNodeId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var day = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var (from, toExclusive) = day.RangeOf(fromDate, toDate);
        var fromMs = from.ToUnixTimeMilliseconds();
        var toMs = toExclusive.ToUnixTimeMilliseconds();

        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        var timestamps = await db.Completions.AsNoTracking()
            // Una registrazione aggiunta dopo ha un'ora segnaposto, a meno che l'utente abbia scritto quando è cominciata.
            .Where(c => c.HabitNodeId == habitNodeId && (!c.IsRetroactive || c.Values.Any(v => v.StartedAtMs != null)) && c.CompletedAtMs >= fromMs && c.CompletedAtMs < toMs)
            // Una sessione sta nell'ora in cui comincia: chi studia dalle 21 alle 23 studia "verso le 21".
            .Select(c => c.Values.Min(v => v.StartedAtMs) ?? c.CompletedAtMs)
            .ToListAsync(ct).ConfigureAwait(false);

        // L'ora locale REALE dell'orologio, non spostata dal reset_time: "di solito verso le 20:00" parla
        // dell'orologio da parete, non del giorno di appartenenza. Il confine decide quali registrazioni
        // entrano nella finestra (sopra), non in quale ora cadono.
        return timestamps.ConvertAll(ms =>
        {
            var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), day.TimeZone);
            return local.Hour * 60 + local.Minute;
        });
    }
}
