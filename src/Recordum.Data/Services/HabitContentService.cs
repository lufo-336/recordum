using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class HabitContentService(IDbContextFactory<RecordumDbContext> dbFactory, IClock clock, IEventBus eventBus) : IHabitContentService
{
    public async ValueTask<HabitContent> GetAsync(Guid habitNodeId, CancellationToken ct = default)
        => (await GetManyAsync([habitNodeId], ct))[habitNodeId];

    public async ValueTask<IReadOnlyDictionary<Guid, HabitContent>> GetManyAsync(IReadOnlyCollection<Guid> habitNodeIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(habitNodeIds);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await ContentRows.LoadAsync(db, habitNodeIds, ct);
        return habitNodeIds.Distinct().ToDictionary(id => id, rows.Now);
    }

    public async ValueTask<Guid> AddElementAsync(Guid habitNodeId, ElementSpec element, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(element);
        var added = element.Id == Guid.Empty ? element with { Id = Guid.NewGuid() } : element;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await CheckAsync(db, habitNodeId, now => now with { Loose = [.. now.Loose, added] }, ct);
        db.Elements.Add(added.ToRow(habitNodeId));
        await db.SaveChangesAsync(ct);
        Announce(habitNodeId);
        return added.Id;
    }

    public async ValueTask UpdateElementAsync(Guid id, Action<Element> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Elements.FirstOrDefaultAsync(e => e.Id == id, ct) is not { } element) return;
        var scaleBefore = element.ScaleTemplateId;
        mutate(element);
        IReadOnlyList<ElementSpec> Changed(IReadOnlyList<ElementSpec> now) => [.. now.Select(e => e.Id == id ? element.ToSpec() : e)];
        var habits = await db.HabitsOf(db.Elements.Where(e => e.Id == id)).ToListAsync(ct);
        foreach (var habit in habits)
            await CheckAsync(db, habit, now => new(Changed(now.Loose), [.. now.Blocks.Select(b => b with { Elements = Changed(b.Elements) })]), ct);
        await EnsureRecordedFitAsync(db, element, scaleBefore, ct);
        await db.SaveChangesAsync(ct);
        habits.ForEach(Announce);
    }

    public async ValueTask RemoveElementAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Elements.FirstOrDefaultAsync(e => e.Id == id && e.RemovedAt == null, ct) is not { } element) return;
        var habits = await db.HabitsOf(db.Elements.Where(e => e.Id == id)).ToListAsync(ct);
        await ElementRemoval.RemoveAsync(db, clock, element, ct);
        await db.SaveChangesAsync(ct);
        habits.ForEach(Announce);
    }

    public async ValueTask<ElementUsage> GetUsageAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await ElementRemoval.UsageAsync(db, id, ct);
    }

    public async ValueTask ReorderAsync(Guid habitNodeId, IReadOnlyList<Guid> ids, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var elements = await db.Elements.Where(e => e.HabitNodeId == habitNodeId && e.RemovedAt == null).ToListAsync(ct);
        var blocks = await db.HabitBlocks.Where(l => l.HabitNodeId == habitNodeId && l.RemovedAt == null).ToListAsync(ct);
        var place = ids.Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        (Guid Id, int Now, Action<int> Put)[] parts =
            [.. elements.Select(e => (e.Id, e.SortOrder, (Action<int>)(i => e.SortOrder = i))), .. blocks.Select(l => (l.BlockId, l.SortOrder, (Action<int>)(i => l.SortOrder = i)))];
        foreach (var (i, part) in parts.OrderBy(p => place.GetValueOrDefault(p.Id, int.MaxValue)).ThenBy(p => p.Now).Index()) part.Put(i);
        await db.SaveChangesAsync(ct);
        Announce(habitNodeId);
    }

    /// <summary>Cambiare scala è come stringere la propria (GIO-23, spec §6): i valori già registrati devono starci.</summary>
    internal static async Task EnsureRecordedFitAsync(RecordumDbContext db, Element element, Guid? scaleBefore, CancellationToken ct)
    {
        if (element.ScaleTemplateId is not { } scaleId || scaleId == scaleBefore) return;
        var scale = await db.ScaleTemplates.AsNoTracking().FirstOrDefaultAsync(s => s.Id == scaleId, ct)
            ?? throw new InvalidOperationException("scale-missing");
        var (measure, habits) = ((await ElementLineage.ResolveAsync(db, [element.Id], ct))[element.Id], db.HabitsOf(db.Elements.Where(e => e.Id == element.Id)));
        var values = await db.CompletionValues
            .Where(v => (v.ElementId == element.Id || (measure.Contains(v.ElementId) && habits.Contains(v.Completion.HabitNodeId))) && v.ValueDecimal != null)
            .Select(v => v.ValueDecimal!.Value).ToListAsync(ct);
        if (ScaleTemplateService.Recorded(values) is { } r)
            ScaleTemplateService.ThrowIfRecordedOutside(scale.MinValue, scale.MaxValue, scale.Precision, r.Min, r.Max, r.HasDecimals);
    }

    private static async Task CheckAsync(RecordumDbContext db, Guid habitNodeId, Func<HabitContent, HabitContent> change, CancellationToken ct)
    {
        var next = change((await ContentRows.LoadAsync(db, [habitNodeId], ct)).Now(habitNodeId));
        if (ContentRules.Problems(next) is { Count: > 0 } problems) throw new HabitContentException(habitNodeId, problems);
    }

    private void Announce(Guid habitNodeId) => eventBus.Publish(new HabitUpdatedPayload(habitNodeId));
}
