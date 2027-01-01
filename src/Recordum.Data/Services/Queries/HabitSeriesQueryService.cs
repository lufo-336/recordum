using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;

namespace Recordum.Data.Services.Queries;

public sealed class HabitSeriesQueryService(
    IDbContextFactory<RecordumDbContext> dbFactory, IResetTimeResolver resetTimes, IClock clock) : IHabitSeriesQueryService
{
    public async ValueTask<IReadOnlyList<SeriesDay>> GetAsync(
        Guid habitNodeId, SeriesWhat what, Guid? measureId, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        if (first > last || (what == SeriesWhat.Measure && measureId is null)) return [];
        var day = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        if (what == SeriesWhat.Days && await db.HabitNodes.AsNoTracking().AnyAsync(n => n.Id == habitNodeId && n.HabitType == HabitType.Resistance, ct).ConfigureAwait(false))
        {
            var periods = await db.AbstinencePeriods.AsNoTracking().Where(p => p.HabitNodeId == habitNodeId).ToListAsync(ct).ConfigureAwait(false);
            var today = day.Today(clock);
            return FreeDays.Between(periods, day, first, last < today ? last : today).Order().Select(d => new SeriesDay(d, 1, 1, 1, 1)).ToList();
        }

        var (start, end) = day.RangeOf(first, last);
        long startMs = start.ToUnixTimeMilliseconds(), endMs = end.ToUnixTimeMilliseconds();
        var records = db.Completions.AsNoTracking().Where(c => c.HabitNodeId == habitNodeId && c.CompletedAtMs >= startMs && c.CompletedAtMs < endMs);
        var values = what switch
        {
            SeriesWhat.Measure => (await records.SelectMany(c => c.Values, (c, v) => new { c.CompletedAtMs, v.ElementId, v.SeriesIndex, v.ValueDecimal, v.ValueInteger, v.ValueSeconds })
                    .Where(v => v.ElementId == measureId).ToListAsync(ct).ConfigureAwait(false))
                .OrderBy(v => v.CompletedAtMs).ThenBy(v => v.SeriesIndex)
                .Select(v => (At: v.CompletedAtMs, Value: v.ValueDecimal ?? v.ValueInteger ?? (decimal?)v.ValueSeconds))
                .Where(v => v.Value is not null).Select(v => (v.At, Value: v.Value!.Value)),
            // Una sessione segnata senza durata è avvenuta, ma non è durata zero.
            SeriesWhat.Duration => (await DurationsAsync(db, habitNodeId, records, ct).ConfigureAwait(false)).OrderBy(c => c.At),
            // Le serie di un allenamento si scrivono anche tutte in una registrazione: ognuna è una volta (come nel calendario).
            _ => (await records.Select(c => new { c.CompletedAtMs, Sets = c.Values.Select(v => v.SeriesIndex).Distinct().Count() }).ToListAsync(ct).ConfigureAwait(false))
                .OrderBy(c => c.CompletedAtMs).Select(c => (At: c.CompletedAtMs, Value: (decimal)Math.Max(1, c.Sets))),
        };
        return values.GroupBy(v => day.DayOf(v.At)).OrderBy(g => g.Key).Select(g =>
        {
            var list = g.Select(v => v.Value).ToList();
            return what == SeriesWhat.Days ? new SeriesDay(g.Key, list.Count, 1, 1, 1) : new SeriesDay(g.Key, list.Count, list.Sum(), list.Max(), list[^1]);
        }).ToList();
    }

    /// <summary>Quanto è durata ogni sessione. Le abitudini col timer nate prima hanno il tempo nel loro primo campo a secondi: vale
    /// quando la registrazione non ha una durata sua, come nella testa dell'abitudine.</summary>
    private static async Task<List<(long At, decimal Value)>> DurationsAsync(RecordumDbContext db, Guid habitNodeId, IQueryable<Completion> records, CancellationToken ct)
    {
        var field = await db.Elements.AsNoTracking().Where(m => m.HabitNodeId == habitNodeId && m.Kind == ElementKind.Time && m.UnitOfMeasureId != null && m.RemovedAt == null)
            .OrderBy(m => m.SortOrder).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var rows = await records.Select(c => new { c.CompletedAtMs, c.DurationSeconds, Written = c.Values.Where(v => v.ElementId == field).Sum(v => v.ValueSeconds) })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => (At: r.CompletedAtMs, Seconds: r.DurationSeconds ?? (r.Written > 0 ? r.Written : null)))
            .Where(r => r.Seconds is not null).Select(r => (r.At, (decimal)r.Seconds!.Value))];
    }
}
