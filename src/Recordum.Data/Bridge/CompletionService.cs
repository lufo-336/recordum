using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Abstractions.Services.Dtos;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Core.Time;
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
        IReadOnlyList<Old.CompletionSegment>? segments = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var habit = await db.HabitNodes.FirstOrDefaultAsync(n => n.Id == draft.HabitNodeId, ct)
            ?? throw new HabitNodeNotFoundException(draft.HabitNodeId);
        if (habit.HabitType is null)
            throw new InvalidCompletionForHabitTypeException(draft.HabitNodeId, default, "node is a group, not a habit");
        ValidatePerType(habit.HabitType.Value, draft, values, segments);
        var row = draft.ToRow();
        db.Completions.Add(row);
        if (values is not null)
        {
            foreach (var v in values)
            {
                v.CompletionId = draft.Id;
                if (v.Id == Guid.Empty) v.Id = Guid.NewGuid();
                db.CompletionValues.Add(v.ToRow());
            }
        }
        if (segments is not null)
        {
            foreach (var s in segments)
            {
                s.CompletionId = draft.Id;
                if (s.Id == Guid.Empty) s.Id = Guid.NewGuid();
                db.CompletionSegments.Add(s.ToRow());
            }
        }
        await db.SaveChangesAsync(ct);
        row.CopyTo(draft);
        LogRecorded(draft.Id, draft.HabitNodeId);
        eventBus.Publish(new CompletionRecordedPayload(draft.Id, draft.HabitNodeId, draft.CompletedAt));
        _ = clock;
        return draft.Id;
    }

    public async ValueTask UpdateAsync(Guid id, Action<Old.Completion> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.Completions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return;
        var old = c.ToOld();
        mutate(old);
        old.CopyTo(c);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new CompletionUpdatedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

    public async ValueTask CorrectSessionAsync(Guid completionId, int? durationSeconds, TimeOnly? newTime, CancellationToken ct = default)
    {
        if (durationSeconds is < 0)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Duration cannot be negative.");
        if (durationSeconds is null && newTime is null) return;

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var c = await db.Completions.FirstOrDefaultAsync(x => x.Id == completionId, ct);
        if (c is null) return;

        var boundary = await resetTimes.GetDayBoundaryAsync(c.HabitNodeId, ct).ConfigureAwait(false);
        var originalDay = boundary.DayOf(c.CompletedAtMs);

        if (newTime is { } targetTime)
        {
            if (c.StartedAtMs is { } origStartMs)
            {
                // Cronometrata: l'ora è l'inizio (risolta vicino all'inizio originale) e l'intervallo trasla intero.
                var targetInstant = ResolveNearestLocalTime(boundary.TimeZone, origStartMs, targetTime);
                var origEndMs = c.EndedAtMs ?? c.CompletedAtMs;
                var newStartMs = targetInstant.ToUnixTimeMilliseconds();
                var deltaMs = newStartMs - origStartMs;
                var newEndMs = origEndMs + deltaMs;
                var newCompletedMs = c.CompletedAtMs + deltaMs;

                c.StartedAtMs = newStartMs;
                c.StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(newStartMs).UtcDateTime;
                c.EndedAtMs = newEndMs;
                c.EndedAt = DateTimeOffset.FromUnixTimeMilliseconds(newEndMs).UtcDateTime;
                c.CompletedAtMs = newCompletedMs;
                c.CompletedAt = DateTimeOffset.FromUnixTimeMilliseconds(newCompletedMs).UtcDateTime;
            }
            else
            {
                // A mano: l'ora è quella della registrazione dentro il giorno originale.
                var targetInstant = ResolveTimeInDay(boundary, originalDay, targetTime, nameof(newTime));
                c.CompletedAtMs = targetInstant.ToUnixTimeMilliseconds();
                c.CompletedAt = targetInstant.UtcDateTime;
            }
        }

        if (durationSeconds is { } newDuration)
        {
            c.DurationSeconds = newDuration;
            if (c.StartedAtMs is { } startMs)
            {
                // Durata netta: la fine si ricalcola come inizio + durata e CompletedAt la segue.
                var newEndMs = startMs + newDuration * 1000L;
                var endDt = DateTimeOffset.FromUnixTimeMilliseconds(newEndMs).UtcDateTime;
                c.EndedAtMs = newEndMs;
                c.EndedAt = endDt;
                c.CompletedAtMs = newEndMs;
                c.CompletedAt = endDt;
            }
        }

        if (boundary.DayOf(c.CompletedAtMs) != originalDay)
            throw new ArgumentOutOfRangeException(
                newTime is not null ? nameof(newTime) : nameof(durationSeconds),
                "Corrected session falls outside the completion's record day.");

        await db.SaveChangesAsync(ct);
        eventBus.Publish(new CompletionUpdatedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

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
        await db.Completions.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        eventBus.Publish(new CompletionDeletedPayload(c.Id, c.HabitNodeId, c.CompletedAt));
    }

    public async ValueTask<Old.Completion?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.Completions
            .Include(c => c.Values)
            .Include(c => c.Segments)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);
        return row?.ToOld();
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
        return rows.ConvertAll(BridgeMaps.ToOld);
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
            .Where(v => v.MetricDefinitionId == metricDefinitionId
                && v.Completion.HabitNodeId == habitNodeId
                && v.Completion.CompletedAtMs >= fromMs
                && v.Completion.CompletedAtMs < toMs)
            .Select(v => new
            {
                v.Completion.CompletedAtMs,
                Numeric = (decimal?)v.ValueDecimal
                    ?? (decimal?)v.ValueInteger
                    ?? (decimal?)v.ValueSeconds
                    ?? 0m,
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

        Guid? primaryMetricId = await db.MetricDefinitions.AsNoTracking()
            .Where(m => m.HabitNodeId == habitNodeId)
            .OrderBy(m => m.SortOrder)
            .Select(m => (Guid?)m.Id)
            .FirstOrDefaultAsync(ct);

        var comps = await db.Completions.AsNoTracking()
            .Where(c => c.HabitNodeId == habitNodeId && c.CompletedAtMs >= fromMs && c.CompletedAtMs < toMs)
            .Select(c => new
            {
                c.CompletedAtMs,
                c.DurationSeconds,
                Values = c.Values.Select(v => new
                {
                    v.SeriesIndex,
                    v.MetricDefinitionId,
                    Numeric = (decimal?)v.ValueDecimal ?? (decimal?)v.ValueInteger ?? (decimal?)v.ValueSeconds ?? 0m,
                }).ToList(),
            })
            .ToListAsync(ct);

        var result = new List<DailyMagnitude>();
        foreach (var g in comps.GroupBy(c => day.DayOf(c.CompletedAtMs)))
        {
            decimal mag = node.HabitType switch
            {
                // Counter/Resistance magnitude = occurrences: each completion counts its distinct
                // series rows, with a floor of 1 so bare occurrences (no values) still count (spec §12).
                HabitType.Resistance or HabitType.Counter =>
                    g.Sum(c => Math.Max(1, c.Values.Select(v => v.SeriesIndex).Distinct().Count())),
                HabitType.State => g.OrderByDescending(c => c.CompletedAtMs)
                    .SelectMany(c => c.Values)
                    .Where(v => primaryMetricId == null || v.MetricDefinitionId == primaryMetricId.Value)
                    .Select(v => v.Numeric)
                    .DefaultIfEmpty(0m)
                    .First(),
                // Action, Journal, null → count completions
                _ => g.Count(),
            };
            long seconds = g.Sum(c => (long)(c.DurationSeconds ?? 0));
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
        IReadOnlyList<Old.CompletionValue>? values,
        IReadOnlyList<Old.CompletionSegment>? segments)
    {
        _ = segments;
        switch (type)
        {
            case HabitType.Action:
            // Counter records occurrences: a bare tap (+1) is valid; series values are optional
            // (spec multivalue §4.1). Resistance records abstinence lapses, also bare.
            case HabitType.Counter:
            case HabitType.Resistance:
                break;
            case HabitType.State:
                if (values is null || values.Count == 0)
                    throw new InvalidCompletionForHabitTypeException(
                        c.HabitNodeId, type,
                        $"{type} completion requires at least one CompletionValue");
                break;
            case HabitType.Journal:
                if (string.IsNullOrWhiteSpace(c.Notes))
                    throw new InvalidCompletionForHabitTypeException(c.HabitNodeId, type, "Journal completion requires Notes");
                break;
        }
    }
}
