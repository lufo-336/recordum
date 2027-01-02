using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Time;
using Recordum.Data.Bridge;

namespace Recordum.Data.Services.Queries;

public sealed class HabitSeriesQueryService(
    IDbContextFactory<RecordumDbContext> dbFactory, IResetTimeResolver resetTimes, IClock clock) : IHabitSeriesQueryService
{
    public async ValueTask<IReadOnlyList<SeriesDay>> GetAsync(
        Guid? habitNodeId, SeriesWhat what, Guid? measureId, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        if (first > last || (what is SeriesWhat.Measure or SeriesWhat.Rounds && measureId is null)) return [];
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        if (habitNodeId is null && what is not (SeriesWhat.Measure or SeriesWhat.Rounds)) throw new ArgumentException($"{what}: in tutte le abitudini si sommano un elemento o un blocco.", nameof(what));
        if (habitNodeId is not { } habit) return await EverywhereAsync(db, what, measureId!.Value, first, last, ct).ConfigureAwait(false);
        var day = await resetTimes.GetDayBoundaryAsync(habit, ct).ConfigureAwait(false);

        if (what == SeriesWhat.Days && await db.HabitNodes.AsNoTracking().AnyAsync(n => n.Id == habit && n.HabitType == HabitType.Resistance, ct).ConfigureAwait(false))
        {
            var periods = await db.AbstinencePeriods.AsNoTracking().Where(p => p.HabitNodeId == habit).ToListAsync(ct).ConfigureAwait(false);
            var today = day.Today(clock);
            return FreeDays.Between(periods, day, first, last < today ? last : today).Order().Select(d => new SeriesDay(d, 1, 1, 1, 1)).ToList();
        }

        var (start, end) = day.RangeOf(first, last);
        long startMs = start.ToUnixTimeMilliseconds(), endMs = end.ToUnixTimeMilliseconds();
        var records = db.Completions.AsNoTracking().Where(c => c.HabitNodeId == habit && c.CompletedAtMs >= startMs && c.CompletedAtMs < endMs);
        var values = what switch
        {
            SeriesWhat.Measure or SeriesWhat.Rounds =>
                (await ReadAsync(records, what, await LineageAsync(db, what, measureId!.Value, ct).ConfigureAwait(false), ct).ConfigureAwait(false)).Select(v => (v.At, v.Value)),
            // Una sessione segnata senza durata è avvenuta, ma non è durata zero.
            SeriesWhat.Duration => (await DurationsAsync(db, habit, records, ct).ConfigureAwait(false)).OrderBy(c => c.At),
            _ => await TimesAsync(db, habit, records, ct).ConfigureAwait(false),
        };
        return ByDay(values.Select(v => (day.DayOf(v.At), what == SeriesWhat.Days ? 1 : v.Value)), sums: what != SeriesWhat.Days);
    }

    /// <summary>Ogni registrazione nel giorno della sua abitudine: due abitudini possono cominciare la giornata a ore diverse.</summary>
    private async Task<IReadOnlyList<SeriesDay>> EverywhereAsync(RecordumDbContext db, SeriesWhat what, Guid measureId, DateOnly first, DateOnly last, CancellationToken ct)
    {
        // Il filtro di HabitNodes lascia fuori quelle nel cestino.
        var records = db.Completions.AsNoTracking().Where(c => db.HabitNodes.Any(n => n.Id == c.HabitNodeId)
            && (what == SeriesWhat.Rounds ? c.Rounds.Any(r => r.BlockId == measureId) : c.Values.Any(v => v.ElementId == measureId)));
        var habits = await records.Select(c => c.HabitNodeId).Distinct().ToListAsync(ct).ConfigureAwait(false);
        if (habits.Count == 0) return [];
        var days = await resetTimes.GetDayBoundariesAsync(habits, ct).ConfigureAwait(false);
        var ranges = days.Values.Select(d => d.RangeOf(first, last)).ToList();
        long startMs = ranges.Min(r => r.From).ToUnixTimeMilliseconds(), endMs = ranges.Max(r => r.ToExclusive).ToUnixTimeMilliseconds();
        var values = await ReadAsync(records.Where(c => c.CompletedAtMs >= startMs && c.CompletedAtMs < endMs), what, [measureId], ct).ConfigureAwait(false);
        return ByDay(values.Select(v => (Day: days[v.Habit].DayOf(v.At), v.Value)).Where(v => v.Day >= first && v.Day <= last), sums: true);
    }

    /// <summary>Dentro un'abitudine un blocco staccato continua la storia di quello di prima.</summary>
    private static async Task<HashSet<Guid>> LineageAsync(RecordumDbContext db, SeriesWhat what, Guid id, CancellationToken ct) => (what == SeriesWhat.Rounds
        ? await ElementLineage.ResolveBlocksAsync(db, [id], ct).ConfigureAwait(false) : await ElementLineage.ResolveAsync(db, [id], ct).ConfigureAwait(false))[id];

    private static List<SeriesDay> ByDay(IEnumerable<(DateOnly Day, decimal Value)> values, bool sums) => values.GroupBy(v => v.Day).OrderBy(g => g.Key).Select(g =>
    {
        var list = g.Select(v => v.Value).ToList();
        return sums ? new SeriesDay(g.Key, list.Count, list.Sum(), list.Max(), list[^1]) : new SeriesDay(g.Key, list.Count, 1, 1, 1);
    }).ToList();

    /// <summary>I valori di questi elementi, o uno per ogni giro di questi blocchi, nell'ordine in cui sono successi.</summary>
    private static async Task<IEnumerable<(Guid Habit, long At, decimal Value)>> ReadAsync(IQueryable<Completion> records, SeriesWhat what, HashSet<Guid> measures, CancellationToken ct)
    {
        if (what == SeriesWhat.Rounds)
            return (await records.SelectMany(c => c.Rounds, (c, r) => new { c.HabitNodeId, c.CompletedAtMs, r.BlockId }).Where(r => measures.Contains(r.BlockId)).ToListAsync(ct).ConfigureAwait(false))
                .OrderBy(r => r.CompletedAtMs).Select(r => (r.HabitNodeId, r.CompletedAtMs, 1m));
        return (await records.SelectMany(c => c.Values, (c, v) => new { c.HabitNodeId, c.CompletedAtMs, v.ElementId, Round = (int?)v.CompletionRound!.RoundIndex, v.CompletionRoundId, v.ValueDecimal, v.ValueSeconds })
                .Where(v => measures.Contains(v.ElementId)).ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(v => v.CompletedAtMs).ThenBy(v => v.Round).ThenBy(v => v.CompletionRoundId)
            .Select(v => (v.HabitNodeId, v.CompletedAtMs, Value: v.ValueDecimal ?? (decimal?)v.ValueSeconds))
            .Where(v => v.Value is not null).Select(v => (v.HabitNodeId, v.CompletedAtMs, v.Value!.Value));
    }

    /// <summary>Le serie di un allenamento possono stare tutte in una registrazione, una per giro: ognuna è una volta (come nel calendario).</summary>
    private static async Task<IEnumerable<(long At, decimal Value)>> TimesAsync(RecordumDbContext db, Guid habitNodeId, IQueryable<Completion> records, CancellationToken ct)
    {
        var sets = (await OldViews.LoadAsync(db, [habitNodeId], ct).ConfigureAwait(false)).SetBlocks(habitNodeId);
        return (await records.Select(c => new { c.CompletedAtMs, Sets = c.Rounds.Count(r => sets.Contains(r.BlockId)) }).ToListAsync(ct).ConfigureAwait(false))
            .OrderBy(c => c.CompletedAtMs).Select(c => (At: c.CompletedAtMs, Value: (decimal)Math.Max(1, c.Sets)));
    }

    /// <summary>Quanto è durata ogni sessione. Le abitudini col timer nate prima hanno il tempo nel loro primo campo a secondi: vale
    /// quando la registrazione non ha una durata sua, come nella testa dell'abitudine.</summary>
    private static async Task<List<(long At, decimal Value)>> DurationsAsync(RecordumDbContext db, Guid habitNodeId, IQueryable<Completion> records, CancellationToken ct)
    {
        var field = await db.Elements.AsNoTracking().Where(m => m.HabitNodeId == habitNodeId && m.Kind == ElementKind.Time && m.UnitOfMeasureId != null && m.RemovedAt == null)
            .OrderBy(m => m.SortOrder).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var times = (await OldViews.LoadAsync(db, [habitNodeId], ct).ConfigureAwait(false)).SessionTimes(habitNodeId);
        var rows = await records.Select(c => new
            {
                c.CompletedAtMs,
                Timed = c.Values.Any(v => times.Contains(v.ElementId)),
                Session = c.Values.Where(v => times.Contains(v.ElementId)).Sum(v => v.ValueSeconds),
                Written = c.Values.Where(v => v.ElementId == field).Sum(v => v.ValueSeconds),
            })
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(r => (At: r.CompletedAtMs, Seconds: r.Timed ? r.Session : r.Written > 0 ? r.Written : null))
            .Where(r => r.Seconds is not null).Select(r => (r.At, (decimal)r.Seconds!.Value))];
    }
}
