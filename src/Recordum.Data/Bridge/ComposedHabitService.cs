using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Scales;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Bridge;

public sealed class ComposedHabitService(IDbContextFactory<RecordumDbContext> dbFactory, IEventBus eventBus) : IComposedHabitService
{
    public async ValueTask<Guid> CreateComposedHabitAsync(ComposedHabitRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var db = await dbFactory.CreateDbContextAsync(ct);

        // Unità e scale nuove arrivano coi loro id, che gli elementi usano già.
        db.UnitsOfMeasure.AddRange(request.NewUnits ?? []);
        foreach (var s in request.NewScales ?? [])
        {
            // La forma si controlla qui come in ScaleTemplateService: una scala sbagliata non entra (la scrive l'editor, ma non solo).
            var shape = ScaleRules.ShapeErrors(s.MinValue, s.MaxValue, s.Anchors.Select(a => a.Value).ToList());
            if (shape.Count > 0) throw new InvalidOperationException(shape[0]);
            // Gli scaglioni arrivano con il nome e senza tag: li costruisce ScaleAnchorTags (trova-o-crea i tag).
            var drafts = s.Anchors.Select(a => new ScaleAnchorDraft(a.Value, a.Label)).ToList();
            s.Anchors.Clear();
            db.ScaleTemplates.Add(s);
            await ScaleAnchorTags.BuildAsync(db, s.Id, drafts, ct);
        }
        if (request.UiPrefs is { } prefs) request.Node.UiPrefsJson = HabitUiPrefsJson.Serialize(prefs);

        var content = await NewContent.AddAsync(db, request.Node.Id, request.Content, ct);
        var node = request.Node.ToRow();
        node.HabitType = OldComposition.TypeOf(content);
        db.HabitNodes.Add(node);
        if (request.Config is { } config) db.HabitConfigs.Add(config.ToRow());
        if (request.Goal is { } goal && content.Has(goal.ElementId, goal.BlockId)) db.Goals.Add(goal);

        await db.SaveChangesAsync(ct);   // un salvataggio solo: nasce tutto o niente
        eventBus.Publish(new HabitCreatedPayload(request.Node.Id));
        return request.Node.Id;
    }
}
