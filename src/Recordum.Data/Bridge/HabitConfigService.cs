using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

public sealed partial class HabitConfigService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ILogger<HabitConfigService> logger,
    IEventBus eventBus) : IHabitConfigService
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "HabitConfig for {HabitNodeId} upserted")]
    private partial void LogUpserted(Guid habitNodeId);

    public async ValueTask<Old.HabitConfig?> GetAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await db.HabitConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.HabitNodeId == habitNodeId, ct))?.ToOld();
    }

    public async ValueTask<IReadOnlyList<Old.HabitConfigHistory>> ListHistoryAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.Set<HabitConfigHistory>().AsNoTracking()
            .Where(h => h.HabitNodeId == habitNodeId)
            .OrderBy(h => h.ValidFrom)
            .ToListAsync(ct);
        return rows.ConvertAll(BridgeMaps.ToOld);
    }

    public async ValueTask UpsertAsync(Guid habitNodeId, Action<Old.HabitConfig> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var content = await ContentSettler.OpenAsync(db, clock, habitNodeId, ct);
        var cfg = await db.HabitConfigs.FirstOrDefaultAsync(c => c.HabitNodeId == habitNodeId, ct);
        if (cfg is null)
        {
            cfg = new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = habitNodeId };
            db.HabitConfigs.Add(cfg);
        }
        var old = cfg.ToOld();
        mutate(old);
        ValidateCrossFields(old);
        old.CopyTo(cfg);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        LogUpserted(habitNodeId);
        // Il cronometro e il quick-add di una schermata aperta dipendono dalla config (modalita', ripetibile):
        // chi la scrive lo dice, come HabitNodeService per nome/colore. Non lo fa la view.
        eventBus.Publish(new HabitUpdatedPayload(habitNodeId));
    }

    public async ValueTask AddSegmentAsync(Guid habitNodeId, Old.SegmentDefinition segment, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Id == Guid.Empty) segment.Id = Guid.NewGuid();
        segment.HabitNodeId = habitNodeId;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var content = await ContentSettler.OpenAsync(db, clock, habitNodeId, ct);
        var row = segment.ToRow();
        db.SegmentDefinitions.Add(row);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        row.CopyTo(segment);
        eventBus.Publish(new HabitUpdatedPayload(habitNodeId));   // i segmenti sono del cronometro della schermata aperta
    }

    public async ValueTask RemoveSegmentAsync(Guid segmentId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var seg = await db.SegmentDefinitions.FirstOrDefaultAsync(s => s.Id == segmentId, ct);
        if (seg is null) return;
        var content = await ContentSettler.OpenAsync(db, clock, seg.HabitNodeId, ct);
        db.SegmentDefinitions.Remove(seg);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new HabitUpdatedPayload(seg.HabitNodeId));
    }

    public async ValueTask<IReadOnlyList<Old.SegmentDefinition>> ListSegmentsAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.SegmentDefinitions.AsNoTracking()
            .Where(s => s.HabitNodeId == habitNodeId)
            .OrderBy(s => s.SortOrder)
            .ToListAsync(ct);
        return rows.ConvertAll(BridgeMaps.ToOld);
    }

    public async ValueTask UpdateSegmentAsync(Guid segmentId, Action<Old.SegmentDefinition> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var seg = await db.SegmentDefinitions.FirstOrDefaultAsync(s => s.Id == segmentId, ct)
            ?? throw new SegmentDefinitionNotFoundException(segmentId);
        var old = seg.ToOld();
        mutate(old);
        old.CopyTo(seg);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new HabitUpdatedPayload(seg.HabitNodeId));
    }

    private static void ValidateCrossFields(Old.HabitConfig c)
    {
        if (c.ScheduleType == ScheduleType.Free)
        {
            // Solo storico: nessun campo di frequenza ha senso, e uno rimasto da prima mentirebbe nei dati.
            c.ScheduleDaysJson = null;
            c.ScheduleWeeklyTarget = null;
            c.ScheduleEveryXDays = null;
            c.ScheduleMonthlyDaysJson = null;
        }
        if (c.ScheduleType == ScheduleType.WeeklyX && (c.ScheduleWeeklyTarget is null or <= 0))
            throw new InvalidOperationException("ScheduleWeeklyTarget must be > 0 when ScheduleType is WeeklyX.");
        if (c.ScheduleType == ScheduleType.EveryXDays && (c.ScheduleEveryXDays is null or <= 0))
            throw new InvalidOperationException("ScheduleEveryXDays must be > 0 when ScheduleType is EveryXDays.");
        if (c.TimerMode == Old.TimerMode.Session && !c.SessionBaseTimer)
            throw new InvalidOperationException("SessionBaseTimer must be true when TimerMode is Session.");
    }
}
