using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>I campi di oggi, scritti come elementi.</summary>
public sealed class MetricDefinitionService(IDbContextFactory<RecordumDbContext> dbFactory, IClock clock, IEventBus eventBus) : IMetricDefinitionService
{
    public async ValueTask<Guid> CreateAsync(Old.MetricDefinition draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var content = await ContentSettler.OpenAsync(db, clock, draft.HabitNodeId, ct);
        var element = ToElement(draft).ToRow(draft.HabitNodeId);
        db.Elements.Add(element);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        (draft.Type, draft.UnitOfMeasureId, draft.UpdatedAtMs) = (OldFields.ToField(element, null).Type, element.UnitOfMeasureId, element.UpdatedAtMs);
        Announce(draft.HabitNodeId);
        return draft.Id;
    }

    public async ValueTask UpdateAsync(Guid id, Action<Old.MetricDefinition> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Elements.FirstOrDefaultAsync(x => x.Id == id, ct) is not { HabitNodeId: { } habitNodeId } element) return;
        var scaleBefore = element.ScaleTemplateId;
        var field = OldFields.ToField(element, null);
        mutate(field);
        var next = ToElement(field);
        // Le schermate di oggi non sanno come si conta né come si dà un voto: finché l'elemento resta della sua specie, quello che non mostrano resta.
        next = next with { OriginId = element.OriginElementId };
        if (next.Kind == element.Kind) next = next with { Look = element.Look, IsCounted = element.IsCounted, Step = element.Step };
        next.CopyTo(element);
        await HabitContentService.EnsureRecordedFitAsync(db, element, scaleBefore, ct);
        await db.SaveChangesAsync(ct);
        Announce(habitNodeId);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Elements.FirstOrDefaultAsync(x => x.Id == id && x.RemovedAt == null, ct) is not { HabitNodeId: { } habitNodeId } element) return;
        var content = await ContentSettler.OpenAsync(db, clock, habitNodeId, ct);
        await ElementRemoval.RemoveAsync(db, clock, element, ct);
        await content.SettleAsync(ct);
        await db.SaveChangesAsync(ct);
        Announce(habitNodeId);
    }

    public async ValueTask<MetricUsage> GetUsageAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var usage = await ElementRemoval.UsageAsync(db, id, ct);
        return new MetricUsage(usage.Values, usage.HasGoal, usage.ChartLines);
    }

    public async ValueTask<IReadOnlyList<Old.MetricDefinition>> ListByHabitAsync(Guid habitNodeId, bool includeRemoved = false, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return (await OldFields.LoadAsync(db, [habitNodeId], includeRemoved, ct)).GetValueOrDefault(habitNodeId) ?? [];
    }

    private static ElementSpec ToElement(Old.MetricDefinition field) => OldComposition.ToElement(field);

    // La forma del quick-add di una schermata aperta (tocco/serie, unita', scala) dipende dalle metriche: chi le scrive lo dice.
    private void Announce(Guid habitNodeId) => eventBus.Publish(new HabitUpdatedPayload(habitNodeId));
}
