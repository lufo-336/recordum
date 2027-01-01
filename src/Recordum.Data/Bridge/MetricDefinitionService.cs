using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

public sealed class MetricDefinitionService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ILogger<MetricDefinitionService> logger,
    IEventBus eventBus) : IMetricDefinitionService
{
    public async ValueTask<Guid> CreateAsync(Old.MetricDefinition draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        CoerceScaleType(draft);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = draft.ToRow();
        db.MetricDefinitions.Add(row);
        await db.SaveChangesAsync(ct);
        row.CopyTo(draft);
        _ = clock; _ = logger;
        Announce(draft.HabitNodeId);
        return draft.Id;
    }

    public async ValueTask UpdateAsync(Guid id, Action<Old.MetricDefinition> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var m = await db.MetricDefinitions.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (m is null) return;
        var scaleBefore = m.ScaleTemplateId;
        var old = m.ToOld();
        mutate(old);
        CoerceScaleType(old);
        old.CopyTo(m);
        // Cambiare scala e' come stringere la propria (GIO-23, spec §6): i valori gia' registrati devono starci.
        if (m.ScaleTemplateId is { } target && target != scaleBefore) await EnsureRecordedFitAsync(db, id, target, ct);
        await db.SaveChangesAsync(ct);
        Announce(m.HabitNodeId);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var habitId = await db.MetricDefinitions.Where(x => x.Id == id).Select(x => (Guid?)x.HabitNodeId).FirstOrDefaultAsync(ct);
        if (habitId is not { } h) return;
        // Le chiavi esterne verso il campo sono Restrict: chi lo usa va via prima, tutto o niente.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await db.CompletionValues.Where(v => v.MetricDefinitionId == id).ExecuteDeleteAsync(ct);
            await db.Goals.Where(g => g.MetricDefinitionId == id).ExecuteDeleteAsync(ct);
            await db.ChartSeries.Where(s => s.MetricDefinitionId == id).ExecuteDeleteAsync(ct);
            await db.MetricDefinitions.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
        }
        Announce(h);
    }

    public async ValueTask<MetricUsage> GetUsageAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return new MetricUsage(
            await db.CompletionValues.CountAsync(v => v.MetricDefinitionId == id, ct),
            await db.Goals.AnyAsync(g => g.MetricDefinitionId == id && !g.IsClosed, ct),
            await db.ChartSeries.CountAsync(s => s.MetricDefinitionId == id, ct));
    }

    public async ValueTask<IReadOnlyList<Old.MetricDefinition>> ListByHabitAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.MetricDefinitions.AsNoTracking()
            .Where(m => m.HabitNodeId == habitNodeId)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(ct);
        return rows.ConvertAll(BridgeMaps.ToOld);
    }

    private static async Task EnsureRecordedFitAsync(RecordumDbContext db, Guid metricId, Guid scaleId, CancellationToken ct)
    {
        var scale = await db.ScaleTemplates.AsNoTracking().FirstOrDefaultAsync(s => s.Id == scaleId, ct)
            ?? throw new InvalidOperationException("scale-missing");
        var values = await db.CompletionValues
            .Where(cv => cv.MetricDefinitionId == metricId && cv.ValueDecimal != null)
            .Select(cv => cv.ValueDecimal!.Value).ToListAsync(ct);
        if (ScaleTemplateService.Recorded(values) is { } r)
            ScaleTemplateService.ThrowIfRecordedOutside(scale.MinValue, scale.MaxValue, scale.Precision, r.Min, r.Max, r.HasDecimals);
    }

    // GIO-23: una scala si legge in decimale (una scala a decimali non sta in un intero): la metrica con scala e' sempre Decimal.
    internal static void CoerceScaleType(Old.MetricDefinition m)
    {
        if (m.ScaleTemplateId is not null) m.Type = MetricType.Decimal;
    }

    // La forma del quick-add di una schermata aperta (tocco/serie, unita', scala) dipende dalle metriche: chi le scrive lo dice.
    private void Announce(Guid habitNodeId) => eventBus.Publish(new HabitUpdatedPayload(habitNodeId));

}
