using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Data.Services;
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
        var row = await db.HabitConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.HabitNodeId == habitNodeId, ct);
        return Compose(row, (await OldViews.LoadAsync(db, [habitNodeId], ct)).Of(habitNodeId), habitNodeId);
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
        var old = Compose(cfg, content.View, habitNodeId)!;
        var (repeatable, shown) = (cfg.Repeatable, old.Repeatable);
        mutate(old);
        ValidateCrossFields(old);
        old.CopyTo(cfg);
        if (old.Repeatable == shown) cfg.Repeatable = repeatable;   // detto da un blocco che si ripete, non dall'abitudine
        content.Timer = (old.HasIntegratedTimer, old.TimerMode);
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
        var element = content.AddInterval(segment);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        (segment.SortOrder, segment.UpdatedAtMs) = (element.SortOrder, element.UpdatedAtMs);
        eventBus.Publish(new HabitUpdatedPayload(habitNodeId));   // gli intervalli sono del cronometro della schermata aperta
    }

    public async ValueTask RemoveSegmentAsync(Guid segmentId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Elements.FirstOrDefaultAsync(e => e.Id == segmentId && e.RemovedAt == null, ct) is not { } element) return;
        var habits = await ContentSettler.RemoveAsync(db, clock, element, ct);
        await db.SaveChangesAsync(ct);
        foreach (var habit in habits) eventBus.Publish(new HabitUpdatedPayload(habit));
    }

    public async ValueTask<IReadOnlyList<Old.SegmentDefinition>> ListSegmentsAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await OldViews.LoadAsync(db, [habitNodeId], ct)).Of(habitNodeId).Segments;
    }

    public async ValueTask UpdateSegmentAsync(Guid segmentId, Action<Old.SegmentDefinition> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var element = await db.Elements.FirstOrDefaultAsync(e => e.Id == segmentId, ct)
            ?? throw new SegmentDefinitionNotFoundException(segmentId);
        var interval = new Old.SegmentDefinition { Id = element.Id, Name = element.Name ?? string.Empty, SortOrder = element.SortOrder };
        mutate(interval);
        (element.Name, element.SortOrder) = (interval.Name, interval.SortOrder);
        await db.SaveChangesAsync(ct);
        foreach (var habit in await db.HabitsOf(db.Elements.Where(e => e.Id == segmentId)).ToListAsync(ct)) eventBus.Publish(new HabitUpdatedPayload(habit));
    }

    /// <summary>Il cronometro e «più volte al giorno» stanno nel contenuto: qui tornano dove le schermate di oggi li cercano. Gli altri campi del timer non hanno
    /// mai avuto effetto: si leggono al valore di partenza.</summary>
    internal static Old.HabitConfig? Compose(HabitConfig? row, OldView view, Guid habitNodeId)
    {
        if (row is null && view is { HasTimer: false, Repeatable: false }) return null;
        var old = row?.ToOld() ?? new Old.HabitConfig { HabitNodeId = habitNodeId };
        (old.HasIntegratedTimer, old.TimerMode, old.Repeatable) = (view.HasTimer, view.Mode, old.Repeatable || view.Repeatable);
        return old;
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
    }
}
