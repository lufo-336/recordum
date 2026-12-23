using System.Collections.Immutable;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Composition;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Data.Services.Queries;

public sealed class HabitTreeQueryService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    IResetTimeResolver resetTimes) : IHabitTreeQueryService
{
    public ValueTask<IReadOnlyList<HomeTreeRow>> GetHomeTreeAsync(CancellationToken ct = default)
        => BuildRowsAsync(n => n.DeletedAt == null, ct);

    public ValueTask<IReadOnlyList<HomeTreeRow>> GetTrashTreeAsync(CancellationToken ct = default)
        => BuildRowsAsync(n => n.DeletedAt != null, ct);

    private async ValueTask<IReadOnlyList<HomeTreeRow>> BuildRowsAsync(
        Expression<Func<HabitNode, bool>> predicate,
        CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        // Un confine PER ABITUDINE, risolto in UNA passata: due abitudini con reset_time diversi
        // vedono giorni diversi nello stesso istante, ed e' tutto il punto della cascata. La versione
        // batch del resolver esiste per questo: qui una await per riga sarebbe una query per riga.
        var nodeIds = await db.HabitNodes.IgnoreQueryFilters().AsNoTracking()
            .Where(predicate).Select(n => n.Id).ToListAsync(ct);
        var boundaries = await resetTimes.GetDayBoundariesAsync(nodeIds, ct).ConfigureAwait(false);
        var appDay = await resetTimes.GetAppDayBoundaryAsync(ct).ConfigureAwait(false);

        var dayCache = new Dictionary<Guid, (DayBoundary Boundary, DateOnly Today)>();
        (DayBoundary Boundary, DateOnly Today) DayOf(Guid habitNodeId)
        {
            if (!dayCache.TryGetValue(habitNodeId, out var cached))
            {
                var resolved = boundaries.TryGetValue(habitNodeId, out var found) ? found : appDay;
                cached = (resolved, resolved.Today(clock));
                dayCache[habitNodeId] = cached;
            }
            return cached;
        }

        // L'unico posto che traduce un istante in una colonna della striscia: 0 = 13 giorni fa,
        // 13 = oggi, secondo il confine dell'abitudine. NON e' piu' una divisione per 86.400.000 —
        // il giorno dipende dall'abitudine e non dura sempre 24 ore (ora legale).
        int? IndexOf(Guid habitNodeId, long ms)
        {
            var (boundary, todayForHabit) = DayOf(habitNodeId);
            var offset = todayForHabit.DayNumber - boundary.DayOf(ms).DayNumber;
            return offset is >= 0 and < 14 ? 13 - offset : null;
        }

        // La finestra da leggere e' l'unione delle finestre: il primo inizio e l'ultima fine fra
        // tutti i confini, cosi' una query sola copre abitudini con reset diversi.
        var windows = boundaries.Values.Append(appDay)
            .Select(b => { var t = b.Today(clock); return b.RangeOf(t.AddDays(-13), t); })
            .ToList();
        var startMs = windows.Min(w => w.From).ToUnixTimeMilliseconds();
        var endMs = windows.Max(w => w.ToExclusive).ToUnixTimeMilliseconds();

        var windowRows = await db.Completions
            .AsNoTracking()
            .Where(c => c.CompletedAtMs >= startMs && c.CompletedAtMs < endMs)
            .Select(c => new { c.HabitNodeId, c.CompletedAtMs, c.DurationSeconds })
            .ToListAsync(ct);

        var bucketsByHabit = new Dictionary<Guid, ImmutableArray<int>>();
        var completedToday = new HashSet<Guid>();
        var todaySessionSeconds = new Dictionary<Guid, long>();
        foreach (var g in windowRows.GroupBy(r => r.HabitNodeId))
        {
            var arr = new int[14];
            long todaySecs = 0;
            foreach (var row in g)
            {
                if (IndexOf(g.Key, row.CompletedAtMs) is not { } i) continue;
                arr[i]++;
                if (i == 13)
                {
                    completedToday.Add(g.Key);
                    todaySecs += row.DurationSeconds ?? 0;
                }
            }
            bucketsByHabit[g.Key] = ImmutableArray.Create(arr);
            if (todaySecs > 0) todaySessionSeconds[g.Key] = todaySecs;
        }

        var emptyHeatmap14 = ImmutableArray.Create(new int[14]);

        var tagLinks = await db.HabitNodeTags
            .AsNoTracking()
            .Select(t => new { t.HabitNodeId, t.TagId })
            .ToListAsync(ct);
        var tagsByHabit = tagLinks
            .GroupBy(t => t.HabitNodeId)
            .ToDictionary(g => g.Key, g => ImmutableArray.CreateRange(g.Select(x => x.TagId)));

        // Primary metric per node (lowest SortOrder) — drives counter total/unit and state value/label.
        var metricRows = await db.MetricDefinitions
            .AsNoTracking()
            .Select(m => new
            {
                m.Id,
                m.HabitNodeId,
                m.SortOrder,
                m.Type,
                m.ScaleTemplateId,
                UnitCode = m.UnitOfMeasure != null ? m.UnitOfMeasure.Code : null,
                UnitSymbol = m.UnitOfMeasure != null ? m.UnitOfMeasure.Symbol : null,
                UnitName = m.UnitOfMeasure != null ? m.UnitOfMeasure.Name : null,
                UnitIsOfficial = m.UnitOfMeasure != null && m.UnitOfMeasure.IsOfficial,
            })
            .ToListAsync(ct);
        var primaryMetricByHabit = metricRows
            .GroupBy(m => m.HabitNodeId)
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.SortOrder).First());
        var habitsWithTimeMetric = metricRows
            .Where(m => m.Type == MetricType.Seconds)
            .Select(m => m.HabitNodeId)
            .ToHashSet();
        var primaryMetricIds = primaryMetricByHabit.Values.Select(m => m.Id).ToHashSet();
        // Le scale degli Stati (con gli scaglioni): la lettura del nome la fa Presentation (GIO-23).
        var stateScaleIds = primaryMetricByHabit.Values.Where(m => m.ScaleTemplateId != null)
            .Select(m => m.ScaleTemplateId!.Value).Distinct().ToList();
        var scalesById = stateScaleIds.Count == 0
            ? new Dictionary<Guid, ScaleTemplate>()
            : (await db.ScaleTemplates.AsNoTracking().Include(s => s.Anchors)
                .Where(s => stateScaleIds.Contains(s.Id)).ToListAsync(ct)).ToDictionary(s => s.Id);

        // Onda 5 / TEL5-1: contatore a sessioni (predicato unico in Core), timer attivi e frequenza Libera.
        var configFlags = await db.HabitConfigs.AsNoTracking()
            .Where(c => (c.HasIntegratedTimer && c.TimerMode != null) || c.ScheduleType == ScheduleType.Free)
            .Select(c => new
            {
                c.HabitNodeId,
                c.HasIntegratedTimer,
                c.TimerMode,
                IsFree = c.ScheduleType == ScheduleType.Free,
            })
            .ToListAsync(ct);
        var timerConfigByHabit = configFlags
            .Where(c => c.HasIntegratedTimer && c.TimerMode != null)
            .ToDictionary(c => c.HabitNodeId, c => (c.HasIntegratedTimer, c.TimerMode));
        var freeHabits = configFlags.Where(c => c.IsFree).Select(c => c.HabitNodeId).ToHashSet();
        var activeTimersByHabit = await db.ActiveTimers.AsNoTracking()
            .Select(t => new { t.HabitNodeId, t.StartedAtMs, t.AccumulatedPausedMs, t.PausedAtMs })
            .ToDictionaryAsync(t => t.HabitNodeId, ct);

        // CompletionValues on each node's primary metric over the whole 14-day window — feeds the
        // counter total / state value of today AND the per-day value strip (2.1-bis: counter
        // mini-bars need daily sums, state ramp cells need the day's last value).
        var windowValueRows = await db.CompletionValues
            .AsNoTracking()
            .Where(cv => cv.Completion.CompletedAtMs >= startMs && cv.Completion.CompletedAtMs < endMs
                         && primaryMetricIds.Contains(cv.MetricDefinitionId))
            .Select(cv => new
            {
                cv.Completion.HabitNodeId,
                cv.Completion.CompletedAtMs,
                cv.ValueDecimal,
                cv.ValueInteger,
                cv.ValueSeconds,
            })
            .ToListAsync(ct);
        var todayValueRows = windowValueRows.Where(r => IndexOf(r.HabitNodeId, r.CompletedAtMs) == 13).ToList();
        var counterTotalsByHabit = todayValueRows
            .GroupBy(r => r.HabitNodeId)
            .ToDictionary(
                g => g.Key,
                g => g.Sum(r => r.ValueDecimal ?? (decimal?)r.ValueInteger ?? (decimal?)r.ValueSeconds ?? 0m));
        var stateLatestByHabit = todayValueRows
            .GroupBy(r => r.HabitNodeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CompletedAtMs).First());

        // Per-day value arrays (index 0 = 13 days ago … 13 = today; null = no value that day).
        // Counter = sum of the day's values; State = the day's last value (point-in-time, last-wins).
        var counterDailySumsByHabit = windowValueRows
            .GroupBy(r => r.HabitNodeId)
            .ToDictionary(g => g.Key, g =>
            {
                var arr = new decimal?[14];
                foreach (var day in g.GroupBy(r => IndexOf(g.Key, r.CompletedAtMs)))
                {
                    if (day.Key is { } i)
                        arr[i] = day.Sum(r => r.ValueDecimal ?? (decimal?)r.ValueInteger ?? (decimal?)r.ValueSeconds ?? 0m);
                }
                return ImmutableArray.Create(arr);
            });
        var stateDailyLastByHabit = windowValueRows
            .GroupBy(r => r.HabitNodeId)
            .ToDictionary(g => g.Key, g =>
            {
                var arr = new decimal?[14];
                foreach (var day in g.GroupBy(r => IndexOf(g.Key, r.CompletedAtMs)))
                {
                    if (day.Key is { } i)
                    {
                        var last = day.OrderByDescending(r => r.CompletedAtMs).First();
                        arr[i] = last.ValueDecimal ?? (decimal?)last.ValueInteger ?? (decimal?)last.ValueSeconds;
                    }
                }
                return ImmutableArray.Create(arr);
            });

        // Resistance: open (Abstaining) or most-recent-closed (Relapsed) period per node.
        var abstinenceRows = await db.AbstinencePeriods
            .AsNoTracking()
            .Select(p => new { p.HabitNodeId, p.StartedAtMs, p.EndedAtMs })
            .ToListAsync(ct);
        // Periodo a durata zero (riparazione dell'unione): resta nell'elenco ma non è una ricaduta né un buco.
        var effectiveAbstinenceRows = abstinenceRows.Where(p => p.EndedAtMs != p.StartedAtMs).ToList();
        var abstinenceByHabit = effectiveAbstinenceRows
            .GroupBy(p => p.HabitNodeId)
            .ToDictionary(g => g.Key, g =>
            {
                var open = g.Where(p => p.EndedAtMs == null)
                    .OrderByDescending(p => p.StartedAtMs)
                    .FirstOrDefault();
                return open is not null
                    ? (Status: AbstinenceStatus.Abstaining, OpenSinceMs: (long?)open.StartedAtMs)
                    : (Status: AbstinenceStatus.Relapsed, OpenSinceMs: (long?)null);
            });

        // Resistance strip = 14-day "abstaining" band from the periods (completion buckets don't apply
        // to abstinence). A day is filled when any period covers it; an open period runs up to now.
        // Il giorno in cui un periodo finisce è una ricaduta, non un giorno pulito (GIO-9): banda a 0 e Lapses vero,
        // anche se quel giorno stesso ne comincia un altro.
        var nowMs = clock.UtcNowMs;
        var abstinenceBandByHabit = effectiveAbstinenceRows
            .GroupBy(p => p.HabitNodeId)
            .ToDictionary(g => g.Key, g =>
            {
                // Le 14 finestre del giorno secondo il confine DI QUESTA abitudine, calcolate una
                // volta sola: non sono 14 fette da 24 ore a partire da un unico startMs.
                var (bandBoundary, bandToday) = DayOf(g.Key);
                var dayWindows = new (long Start, long End)[14];
                for (var i = 0; i < 14; i++)
                {
                    var (s, e) = bandBoundary.RangeOf(bandToday.AddDays(i - 13));
                    dayWindows[i] = (s.ToUnixTimeMilliseconds(), e.ToUnixTimeMilliseconds());
                }
                var arr = new int[14];
                var lapses = new bool[14];
                foreach (var p in g)
                {
                    var pStart = p.StartedAtMs;
                    var pEnd = p.EndedAtMs ?? nowMs;
                    for (var i = 0; i < 14; i++)
                    {
                        var (dayStart, dayEnd) = dayWindows[i];
                        if (pStart < dayEnd && pEnd >= dayStart) arr[i] = 4; // abstaining that day → full band step
                        if (p.EndedAtMs is { } ended && ended >= dayStart && ended < dayEnd) lapses[i] = true;
                    }
                }
                for (var i = 0; i < 14; i++)
                    if (lapses[i]) arr[i] = 0;
                return (Band: ImmutableArray.Create(arr), Lapses: ImmutableArray.Create(lapses));
            });

        var raw = await db.HabitNodes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(predicate)
            .Select(n => new
            {
                n.Id,
                n.ParentId,
                n.Name,
                n.SortOrder,
                n.Color,
                n.Icon,
                n.HabitType,
                n.PinScope,
                n.IsArchived,
                LastCompletionAt = db.Completions
                    .Where(c => c.HabitNodeId == n.Id)
                    .OrderByDescending(c => c.CompletedAtMs)
                    .Select(c => (DateTime?)c.CompletedAt)
                    .FirstOrDefault(),
                ChildCount = db.HabitNodes.Count(child => child.ParentId == n.Id && child.DeletedAt == null),
            })
            .ToListAsync(ct);

        return raw.Select(r =>
            {
                var completions14 = bucketsByHabit.TryGetValue(r.Id, out var arr14) ? arr14 : emptyHeatmap14;
                var completions7 = ImmutableArray.Create(completions14.Skip(7).ToArray());

                decimal? todayCounterTotal = null;
                string? todayCounterUnitCode = null;
                string? todayCounterUnitSymbol = null;
                string? todayCounterUnitName = null;
                bool todayCounterUnitIsOfficial = false;
                bool todayCounterIsDuration = false;
                decimal? todayStateValue = null;
                ScaleTemplate? stateScale = null;
                var abstinenceStatus = AbstinenceStatus.NotStarted;
                long? abstinenceOpenSinceMs = null;
                ImmutableArray<bool> lapses14 = default;
                int? journalEntriesThisWeek = null;
                var values14 = default(ImmutableArray<decimal?>);

                switch (r.HabitType)
                {
                    case HabitType.Counter:
                        todayCounterTotal = counterTotalsByHabit.TryGetValue(r.Id, out var total) ? total : 0m;
                        if (counterDailySumsByHabit.TryGetValue(r.Id, out var sums)) values14 = sums;
                        if (primaryMetricByHabit.TryGetValue(r.Id, out var counterMetric))
                        {
                            todayCounterUnitCode = counterMetric.UnitCode;
                            todayCounterUnitSymbol = counterMetric.UnitSymbol;
                            todayCounterUnitName = counterMetric.UnitName;
                            todayCounterUnitIsOfficial = counterMetric.UnitIsOfficial;
                            // A duration (Seconds) metric stores value_seconds; the total must be shown
                            // in the metric's own unit (90s on a "minutes" metric = 1.5), not the raw
                            // second count with a "minutes" label (which read "90 minutes" for 90s).
                            todayCounterIsDuration = counterMetric.Type == MetricType.Seconds;
                            if (todayCounterTotal is { } secs)
                                todayCounterTotal = Recordum.Core.Formatting.SecondsDisplay.ConvertTotal(
                                    secs, todayCounterIsDuration, counterMetric.UnitCode);
                        }
                        else
                        {
                            // Bare counter (no metrics): there is nothing to sum, so the total is the
                            // occurrence count — each tap = 1. Same rule as CounterTodayContent and the
                            // day-summary strip; without it the row alone read 0 for a day of taps.
                            todayCounterTotal = completions14[13];
                        }
                        break;
                    case HabitType.State:
                        if (stateDailyLastByHabit.TryGetValue(r.Id, out var lastVals)) values14 = lastVals;
                        if (stateLatestByHabit.TryGetValue(r.Id, out var latest))
                            todayStateValue = latest.ValueDecimal ?? latest.ValueInteger;
                        if (primaryMetricByHabit.TryGetValue(r.Id, out var stateMetric)
                            && stateMetric.ScaleTemplateId is { } stateScaleId)
                            scalesById.TryGetValue(stateScaleId, out stateScale);
                        break;
                    case HabitType.Resistance:
                        if (abstinenceByHabit.TryGetValue(r.Id, out var abst))
                        {
                            abstinenceStatus = abst.Status;
                            abstinenceOpenSinceMs = abst.OpenSinceMs;
                        }
                        if (abstinenceBandByHabit.TryGetValue(r.Id, out var band))
                        {
                            completions14 = band.Band;
                            completions7 = ImmutableArray.Create(band.Band.Skip(7).ToArray());
                            lapses14 = band.Lapses;
                        }
                        break;
                    case HabitType.Journal:
                        journalEntriesThisWeek = completions7.Sum();
                        break;
                    case HabitType.Action:
                    default:
                        break;
                }

                var isSession = timerConfigByHabit.TryGetValue(r.Id, out var timerCfg)
                    && SessionCounterRules.IsSessionCounter(
                        r.HabitType,
                        timerCfg.HasIntegratedTimer,
                        timerCfg.TimerMode,
                        habitsWithTimeMetric.Contains(r.Id),
                        primaryMetricByHabit.ContainsKey(r.Id));
                var activeTimer = isSession && activeTimersByHabit.TryGetValue(r.Id, out var at) ? at : null;

                return new HomeTreeRow(
                    HabitNodeId: r.Id,
                    ParentId: r.ParentId,
                    Name: r.Name,
                    ColorHex: r.Color,
                    HabitType: r.HabitType,
                    LastCompletionAt: r.LastCompletionAt,
                    CurrentStreakCount: 0,
                    IsCompletedToday: completedToday.Contains(r.Id),
                    PinScope: r.PinScope,
                    ChildCount: r.ChildCount,
                    IsArchived: r.IsArchived,
                    CompletionsLast7Days: completions7,
                    TagIds: tagsByHabit.TryGetValue(r.Id, out var tids) ? tids : ImmutableArray<Guid>.Empty,
                    CompletionsLast14Days: completions14,
                    TodayCounterTotal: todayCounterTotal,
                    TodayCounterUnitCode: todayCounterUnitCode,
                    TodayStateValue: todayStateValue,
                    StateScale: stateScale,
                    AbstinenceStatus: abstinenceStatus,
                    AbstinenceOpenSinceMs: abstinenceOpenSinceMs,
                    JournalEntriesThisWeek: journalEntriesThisWeek,
                    Icon: r.Icon,
                    SortOrder: r.SortOrder,
                    ValuesLast14Days: values14,
                    TodayCounterIsDuration: todayCounterIsDuration,
                    HabitDay: r.HabitType is null ? null : DayOf(r.Id).Boundary,
                    AppDay: r.HabitType is null ? null : appDay,
                    TodayCounterUnitSymbol: todayCounterUnitSymbol,
                    TodayCounterUnitName: todayCounterUnitName,
                    TodayCounterUnitIsOfficial: todayCounterUnitIsOfficial,
                    LapsesLast14Days: lapses14,
                    HasSessionTimer: isSession,
                    IsSessionTimerRunning: activeTimer is not null,
                    IsFreeSchedule: r.HabitType is not null && freeHabits.Contains(r.Id),
                    TodaySessionCount: isSession ? completions14[13] : 0,
                    TodaySessionSeconds: isSession ? todaySessionSeconds.GetValueOrDefault(r.Id) : 0,
                    SessionTimerStartedAtMs: activeTimer?.StartedAtMs,
                    SessionTimerAccumulatedPausedMs: activeTimer?.AccumulatedPausedMs ?? 0,
                    SessionTimerPausedAtMs: activeTimer?.PausedAtMs);
            })
            .ToList();
    }
}
