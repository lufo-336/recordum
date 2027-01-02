using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Recordings;
using Recordum.Core.Time;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

public sealed partial class CompletionService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ILogger<CompletionService> logger,
    IEventBus eventBus,
    IResetTimeResolver resetTimes) : ICompletionService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Completion {Id} recorded for habit {HabitId}")]
    private partial void LogRecorded(Guid id, Guid habitId);

    public async ValueTask<Guid> RecordAsync(
        Old.Completion draft,
        IReadOnlyList<Old.CompletionValue>? values = null,
        int interval = 0,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        values ??= [];
        if (values.Select(v => v.SeriesIndex).Distinct().Count() > 1) throw new ArgumentException($"Più serie si registrano con {nameof(RecordSetsAsync)}.", nameof(values));
        if (draft is { DurationSeconds: null, StartedAtMs: not null }) throw new ArgumentException("Un inizio senza la durata non dice quanto è durata.", nameof(draft));

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var (type, bridge) = await OpenAsync(db, draft.HabitNodeId, ct);
        ValidatePerType(type, draft, values);
        var (loose, rounds) = bridge.ToNew(values);
        var content = bridge.Content;
        if (draft.DurationSeconds is { } seconds) content = PlaceTime(db, bridge, draft.HabitNodeId, interval, id => TimeOf(id, seconds, draft), loose, rounds);
        if (bridge.View.CountedElementId is { } counted) loose.Add(new RecordingValue(counted, content.Loose(draft.HabitNodeId).First(e => e.Id == counted).Step ?? 1));

        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        var row = draft.ToRow();
        db.Completions.Add(row);
        await RecordingRows.PutAsync(db, content, row, loose, rounds, ct);
        await RecordingRows.PutNoteAsync(db, row, draft.Notes, ct);
        await RecordingRows.SettleAsync(db, row, resetTimes, ct);
        await db.SaveChangesAsync(ct);
        row.CopyTo(draft);
        foreach (var value in values) value.CompletionId = row.Id;
        Announce(row);
        return row.Id;
    }

    /// <summary>Mette la durata dove l'abitudine tiene il suo tempo.</summary>
    /// <returns>Il contenuto, con l'elemento che è servito aggiungere.</returns>
    private ContentRows PlaceTime(
        RecordumDbContext db, CompletionBridge bridge, Guid habitNodeId, int interval, Func<Guid, RecordingValue> time, List<RecordingValue> loose, List<RecordingRound> rounds)
    {
        var content = bridge.Content;
        var place = bridge.TimePlace(interval);
        if (place is null)
        {
            place = bridge.AddAside(db, clock, ElementKind.Time);
            content = content.With(place);
        }

        if (place.BlockId is not { } block) loose.Add(time(place.Id));
        else if (rounds.FindIndex(r => r.BlockId == block) is >= 0 and var at) rounds[at] = rounds[at] with { Values = [.. rounds[at].Values, time(place.Id)] };
        else rounds.Add(new RecordingRound(null, block, [time(place.Id)]));
        return content;
    }

    private static RecordingValue TimeOf(Guid elementId, int seconds, Old.Completion draft)
    {
        if (draft.StartedAtMs is not { } start) return new RecordingValue(elementId, Seconds: seconds);
        var end = draft.EndedAtMs ?? start + (seconds * 1000L);
        return new RecordingValue(elementId, Seconds: seconds, StartedAt: DateTimeOffset.FromUnixTimeMilliseconds(start), EndedAt: DateTimeOffset.FromUnixTimeMilliseconds(end),
            PausedSeconds: Math.Max(0, (int)((end - start) / 1000) - seconds));
    }

    public async ValueTask<IReadOnlyList<Guid>> RecordSetsAsync(Old.Completion draft, IReadOnlyList<Old.CompletionSet> sets, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(sets);
        if (sets.Count == 0 || sets.Any(s => s.Values.Count == 0)) throw new ArgumentException("Una serie ha almeno un valore.", nameof(sets));
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var (type, bridge) = await OpenAsync(db, draft.HabitNodeId, ct);
        foreach (var set in sets) ValidatePerType(type, draft, set.Values);

        var parts = sets.Select(s => (s.Label, Parts: bridge.ToNew(s.Values))).ToList();
        // Le serie di un blocco sono i giri di una registrazione. Quelle di campi sciolti sono registrazioni: un blocco che l'utente non ha fatto non si inventa.
        if (parts.TrueForAll(p => p.Parts.Loose.Count == 0))
            parts = [(parts.Count == 1 ? parts[0].Label : null, ([], [.. parts.SelectMany(p => p.Parts.Rounds)]))];

        // Un millisecondo l'una dall'altra, per tenerne l'ordine; all'indietro, se in avanti si finirebbe nel giorno dopo.
        var day = await resetTimes.GetDayBoundaryAsync(draft.HabitNodeId, ct).ConfigureAwait(false);
        var first = draft.CompletedAtMs;
        if (day.DayOf(first + parts.Count - 1) != day.DayOf(first)) first -= parts.Count - 1;

        var rows = new List<Completion>();
        foreach (var (i, (label, (loose, rounds))) in parts.Index())
        {
            var row = draft.ToRow();
            row.Id = i == 0 && draft.Id != Guid.Empty ? draft.Id : Guid.NewGuid();
            row.Label = label;
            if (parts.Count > 1) (row.CompletedAt, row.CompletedAtMs) = (DateTimeOffset.FromUnixTimeMilliseconds(first + i).UtcDateTime, first + i);
            db.Completions.Add(row);
            await RecordingRows.PutAsync(db, bridge.Content, row, loose, rounds, ct);
            if (i == 0) await RecordingRows.PutNoteAsync(db, row, draft.Notes, ct);
            await RecordingRows.SettleAsync(db, row, resetTimes, ct);
            rows.Add(row);
        }
        await db.SaveChangesAsync(ct);
        rows.ForEach(Announce);
        return [.. rows.Select(r => r.Id)];
    }

    /// <summary>L'abitudine su cui si registra, e di che cosa è fatta.</summary>
    private static async Task<(HabitType Type, CompletionBridge Bridge)> OpenAsync(RecordumDbContext db, Guid habitNodeId, CancellationToken ct)
    {
        var habit = await db.HabitNodes.AsNoTracking().FirstOrDefaultAsync(n => n.Id == habitNodeId, ct) ?? throw new HabitNodeNotFoundException(habitNodeId);
        return (habit.HabitType ?? throw new InvalidCompletionForHabitTypeException(habitNodeId, default, "node is a group, not a habit"), await BridgeAsync(db, habitNodeId, ct));
    }

    private static async Task<CompletionBridge> BridgeAsync(RecordumDbContext db, Guid habitNodeId, CancellationToken ct) =>
        new(await OldViews.LoadAsync(db, [habitNodeId], ct), habitNodeId);

    private void Announce(Completion row)
    {
        LogRecorded(row.Id, row.HabitNodeId);
        eventBus.Publish(new CompletionRecordedPayload(row.Id, row.HabitNodeId, row.CompletedAt));
    }

    public async ValueTask UpdateAsync(Guid id, Action<Old.Completion> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await RecordingRows.Whole(db).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return;
        var old = (await BridgeAsync(db, c.HabitNodeId, ct)).ToOld(c);
        var times = (old.DurationSeconds, old.StartedAtMs, old.EndedAtMs);
        mutate(old);
        if (times != (old.DurationSeconds, old.StartedAtMs, old.EndedAtMs)) throw new NotSupportedException($"La durata si corregge con {nameof(CorrectSessionAsync)}.");
        old.CopyTo(c);
        await RecordingRows.PutNoteAsync(db, c, old.Notes, ct);
        await RecordingRows.SettleAsync(db, c, resetTimes, ct);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new CompletionUpdatedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

    public async ValueTask CorrectSessionAsync(Guid completionId, int? durationSeconds, TimeOnly? newTime, CancellationToken ct = default)
    {
        if (durationSeconds is < 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Duration cannot be negative.");
        if (durationSeconds is null && newTime is null) return;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await RecordingRows.Whole(db).FirstOrDefaultAsync(x => x.Id == completionId, ct);
        if (c is null) return;

        var boundary = await resetTimes.GetDayBoundaryAsync(c.HabitNodeId, ct).ConfigureAwait(false);
        var originalDay = boundary.DayOf(c.CompletedAtMs);
        var bridge = await BridgeAsync(db, c.HabitNodeId, ct);
        var times = bridge.TimesOf(c);

        if (newTime is { } targetTime)
        {
            if (times.Min(t => t.StartedAtMs) is { } origStartMs)
            {
                // Cronometrata: l'ora è l'inizio (risolta vicino all'inizio originale) e l'intervallo trasla intero.
                var deltaMs = ResolveNearestLocalTime(boundary.TimeZone, origStartMs, targetTime).ToUnixTimeMilliseconds() - origStartMs;
                foreach (var time in times) (time.StartedAtMs, time.EndedAtMs) = (time.StartedAtMs + deltaMs, time.EndedAtMs + deltaMs);
                Move(c, c.CompletedAtMs + deltaMs);
            }
            else
            {
                // A mano: l'ora è quella della registrazione dentro il giorno originale.
                Move(c, ResolveTimeInDay(boundary, originalDay, targetTime, nameof(newTime)).ToUnixTimeMilliseconds());
            }
        }

        if (durationSeconds is { } total && times.Count == 0)
        {
            var (loose, rounds) = RecordingRows.Read(c);
            await RecordingRows.PutAsync(db, PlaceTime(db, bridge, c.HabitNodeId, 0, id => new RecordingValue(id, Seconds: total), loose, rounds), c, loose, rounds, ct);
        }
        else if (durationSeconds is { } newDuration)
        {
            var shares = TimeShares.Correct([.. times.Select(t => t.ValueSeconds ?? 0)], newDuration);
            var changed = false;
            foreach (var (time, seconds) in times.Zip(shares).Where(t => t.First.ValueSeconds != t.Second))
            {
                time.ValueSeconds = seconds;
                changed = true;
                // Durata netta: la fine si ricalcola come inizio + durata, e la pausa non c'è più.
                if (time.StartedAtMs is { } startMs) (time.EndedAtMs, time.PausedSeconds) = (startMs + (seconds * 1000L), 0);
            }
            // La registrazione segue la fine dell'ultimo tempo che è rimasto.
            if (changed && (times.LastOrDefault(t => t.ValueSeconds > 0) ?? times[0]).EndedAtMs is { } endMs) Move(c, endMs);
        }

        if (boundary.DayOf(c.CompletedAtMs) != originalDay)
            throw new ArgumentOutOfRangeException(
                newTime is not null ? nameof(newTime) : nameof(durationSeconds),
                "Corrected session falls outside the completion's record day.");

        RecordingRows.Touch(db, c);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new CompletionUpdatedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

    private static void Move(Completion c, long toMs) => (c.CompletedAt, c.CompletedAtMs) = (DateTimeOffset.FromUnixTimeMilliseconds(toMs).UtcDateTime, toMs);

    private static DateTimeOffset ResolveNearestLocalTime(TimeZoneInfo tz, long origStartMs, TimeOnly targetTime)
    {
        // Solo orari locali candidati (la mezzanotte di calendario dell'inizio ±1): nessun giorno di appartenenza si
        // deriva qui, quello lo controlla DayBoundary in CorrectSessionAsync.
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(origStartMs), tz);
        var wallAtTarget = local.DateTime.Date + targetTime.ToTimeSpan();
        DateTimeOffset best = default;
        var bestDistance = long.MaxValue;
        foreach (var wall in (DateTime[])[wallAtTarget, wallAtTarget.AddDays(-1), wallAtTarget.AddDays(1)])
        {
            var candidate = ResolveLocalWallTime(tz, wall);
            var distance = Math.Abs(candidate.ToUnixTimeMilliseconds() - origStartMs);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }
        return best;
    }

    private static DateTimeOffset ResolveTimeInDay(
        DayBoundary boundary, DateOnly recordDay, TimeOnly targetTime, string paramName)
    {
        var calendarDate = targetTime >= boundary.ResetTime ? recordDay : recordDay.AddDays(1);
        var instant = ResolveLocalWallTime(boundary.TimeZone, calendarDate.ToDateTime(targetTime));
        if (boundary.DayOf(instant) != recordDay)
            throw new ArgumentOutOfRangeException(paramName, "Time falls outside the completion's record day.");
        return instant;
    }

    private static DateTimeOffset ResolveLocalWallTime(TimeZoneInfo tz, DateTime wall)
    {
        wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        while (tz.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
        var offset = tz.IsAmbiguousTime(wall)
            ? tz.GetAmbiguousTimeOffsets(wall).Max()
            : tz.GetUtcOffset(wall);
        return new DateTimeOffset(wall, offset);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.Completions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return;
        await RecordingRows.DeleteAsync(db, id, ct);
        eventBus.Publish(new CompletionDeletedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

    public async ValueTask<Old.Completion?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await RecordingRows.Whole(db)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        return row is null ? null : (await BridgeAsync(db, row.HabitNodeId, ct)).ToOld(row);
    }

    public async ValueTask<IReadOnlyList<Old.Completion>> ListByHabitAsync(
        Guid habitNodeId,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        int? take = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var q = db.Completions
            .AsNoTracking()
            .Include(c => c.Values)
            .Where(c => c.HabitNodeId == habitNodeId);
        if (fromUtc is { } f)
        {
            var fMs = f.ToUnixTimeMilliseconds();
            q = q.Where(c => c.CompletedAtMs >= fMs);
        }
        if (toUtc is { } t)
        {
            var tMs = t.ToUnixTimeMilliseconds();
            q = q.Where(c => c.CompletedAtMs <= tMs);
        }
        var ordered = q.OrderByDescending(c => c.CompletedAtMs);
        var rows = take is { } n
            ? await ordered.Take(n).ToListAsync(ct)
            : await ordered.ToListAsync(ct);
        var bridge = await BridgeAsync(db, habitNodeId, ct);
        // A parte: insieme ai valori farebbero una riga per ogni coppia.
        var texts = (await bridge.Carried(db.Notes.AsNoTracking().Where(n => n.HabitNodeId == habitNodeId)).Where(n => q.Any(c => c.Id == n.CompletionId)).ToListAsync(ct)).ToLookup(n => n.CompletionId!.Value);
        foreach (var row in rows) row.Texts.AddRange(texts[row.Id]);
        if (bridge.Content.Blocks(habitNodeId).Any())
        {
            var rounds = (await db.CompletionRounds.AsNoTracking().Where(r => q.Any(c => c.Id == r.CompletionId)).ToListAsync(ct)).ToLookup(r => r.CompletionId);
            foreach (var row in rows) row.Rounds.AddRange(rounds[row.Id]);
        }
        return rows.ConvertAll(bridge.ToOld);
    }

    public async ValueTask<IReadOnlyList<HeatmapCell>> GetHeatmapAsync(
        Guid habitNodeId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken ct = default)
    {
        var day = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var (from, toExclusive) = day.RangeOf(fromDate, toDate);
        var fromMs = from.ToUnixTimeMilliseconds();
        var toMs = toExclusive.ToUnixTimeMilliseconds();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.Completions.AsNoTracking()
            .Where(c => c.HabitNodeId == habitNodeId && c.CompletedAtMs >= fromMs && c.CompletedAtMs < toMs)
            .Select(c => new { c.CompletedAtMs, c.IsRetroactive })
            .ToListAsync(ct);
        return rows
            .GroupBy(r => day.DayOf(r.CompletedAtMs))
            .Select(g => new HeatmapCell(g.Key, g.Count(), g.Count(x => x.IsRetroactive)))
            .OrderBy(c => c.Date)
            .ToList();
    }

    public async ValueTask<IReadOnlyList<DailyValue>> GetDailySumAsync(
        Guid habitNodeId, Guid metricDefinitionId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var day = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var (from, toExclusive) = day.RangeOf(fromDate, toDate);
        var fromMs = from.ToUnixTimeMilliseconds();
        var toMs = toExclusive.ToUnixTimeMilliseconds();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.CompletionValues.AsNoTracking()
            .Where(v => v.ElementId == metricDefinitionId
                && v.Completion.HabitNodeId == habitNodeId
                && v.Completion.CompletedAtMs >= fromMs
                && v.Completion.CompletedAtMs < toMs)
            .Select(v => new
            {
                v.Completion.CompletedAtMs,
                Numeric = (decimal?)v.ValueDecimal ?? (decimal?)v.ValueSeconds ?? 0m,
            })
            .ToListAsync(ct);
        return rows
            .GroupBy(r => day.DayOf(r.CompletedAtMs))
            .Select(g => new DailyValue(g.Key, g.Sum(x => x.Numeric)))
            .OrderBy(d => d.Date)
            .ToList();
    }

    public async ValueTask<IReadOnlyList<DailyMagnitude>> GetDailyMagnitudeAsync(
        Guid habitNodeId, int year, int month, CancellationToken ct = default)
    {
        var day = await resetTimes.GetDayBoundaryAsync(habitNodeId, ct).ConfigureAwait(false);
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var (from, toExclusive) = day.RangeOf(first, last);
        var fromMs = from.ToUnixTimeMilliseconds();
        var toMs = toExclusive.ToUnixTimeMilliseconds();

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var node = await db.HabitNodes.AsNoTracking()
            .Where(n => n.Id == habitNodeId)
            .Select(n => new { n.HabitType })
            .FirstOrDefaultAsync(ct);
        if (node is null) return [];

        var views = await OldViews.LoadAsync(db, [habitNodeId], ct);
        var primaryMetricId = views.Fields(habitNodeId) is [var primary, ..] ? primary.Id : (Guid?)null;
        var (times, sets) = (views.SessionTimes(habitNodeId), views.SetBlocks(habitNodeId));

        var comps = await db.Completions.AsNoTracking()
            .Where(c => c.HabitNodeId == habitNodeId && c.CompletedAtMs >= fromMs && c.CompletedAtMs < toMs)
            .Select(c => new
            {
                c.CompletedAtMs,
                Rounds = c.Rounds.Count(r => sets.Contains(r.BlockId)),
                Values = c.Values.Select(v => new
                {
                    v.ElementId,
                    v.ValueSeconds,
                    Numeric = (decimal?)v.ValueDecimal ?? (decimal?)v.ValueSeconds ?? 0m,
                }).ToList(),
            })
            .ToListAsync(ct);

        var result = new List<DailyMagnitude>();
        foreach (var g in comps.GroupBy(c => day.DayOf(c.CompletedAtMs)))
        {
            decimal mag = node.HabitType switch
            {
                // Counter/Resistance magnitude = occurrences: each completion counts the rounds of its
                // blocks, with a floor of 1 so bare occurrences (no values) still count (spec §12).
                HabitType.Resistance or HabitType.Counter => g.Sum(c => Math.Max(1, c.Rounds)),
                HabitType.State => g.OrderByDescending(c => c.CompletedAtMs)
                    .SelectMany(c => c.Values)
                    .Where(v => primaryMetricId == null || v.ElementId == primaryMetricId.Value)
                    .Select(v => v.Numeric)
                    .DefaultIfEmpty(0m)
                    .First(),
                // Action, Journal, null → count completions
                _ => g.Count(),
            };
            long seconds = g.SelectMany(c => c.Values).Where(v => times.Contains(v.ElementId)).Sum(v => (long)(v.ValueSeconds ?? 0));
            // Every group corresponds to a real completion on that day, so the day is always reported
            // (CR5): a State day on a 0-based scale yields mag == 0 yet must still appear — dropping it
            // made the calendar cell indistinguishable from "no registration". Counter/Resistance floor
            // at 1 and Action/Journal count ≥ 1, so this is a no-op for them.
            result.Add(new DailyMagnitude(g.Key, mag, seconds));
        }
        return result.OrderBy(d => d.Date).ToList();
    }

    private static void ValidatePerType(
        HabitType type, Old.Completion c,
        IReadOnlyList<Old.CompletionValue> values)
    {
        switch (type)
        {
            case HabitType.Action:
            // Counter records occurrences: a bare tap (+1) is valid; series values are optional
            // (spec multivalue §4.1). Resistance records abstinence lapses, also bare.
            case HabitType.Counter:
            case HabitType.Resistance:
                break;
            case HabitType.State:
                if (values.Count == 0)
                    throw new InvalidCompletionForHabitTypeException(
                        c.HabitNodeId, type,
                        $"{type} completion requires at least one CompletionValue");
                break;
            case HabitType.Journal:
                throw new InvalidCompletionForHabitTypeException(c.HabitNodeId, type, $"A diary page is written by {nameof(IDiaryService)}");
        }
    }
}
