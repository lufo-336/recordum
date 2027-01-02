using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Scales;
using Recordum.Data.Services;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

public sealed class ComposedHabitService(IDbContextFactory<RecordumDbContext> dbFactory, IClock clock, IEventBus eventBus) : IComposedHabitService
{
    public async ValueTask<Guid> CreateComposedHabitAsync(ComposedHabitRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Staged units/scales arrive with pre-assigned Guids and are added before the metrics
        // that reference them by Id (no code-based resolution on this path — that lives only
        // in HabitTemplateService.InstantiateAsync).
        foreach (var u in request.NewUnits ?? []) db.UnitsOfMeasure.Add(u);
        foreach (var s in request.NewScales ?? [])
        {
            // La forma si controlla qui come in ScaleTemplateService: un payload sbagliato non entra (lo scrive l'editor, ma non solo).
            var shape = ScaleRules.ShapeErrors(s.MinValue, s.MaxValue, s.Anchors.Select(a => a.Value).ToList());
            if (shape.Count > 0) throw new InvalidOperationException(shape[0]);
            // Gli scaglioni arrivano con il nome e senza tag: li costruisce ScaleAnchorTags (trova-o-crea i tag).
            var drafts = s.Anchors.Select(a => new ScaleAnchorDraft(a.Value, a.Label)).ToList();
            s.Anchors.Clear();
            db.ScaleTemplates.Add(s);
            await ScaleAnchorTags.BuildAsync(db, s.Id, drafts, ct);
        }
        // ui_prefs is serialized onto the node before Add, inside this transaction — no post-hoc
        // write (closes W24-R1).
        if (request.UiPrefs is { } prefs) request.Node.UiPrefsJson = HabitUiPrefsJson.Serialize(prefs);
        db.HabitNodes.Add(request.Node.ToRow());
        if (request.Config is not null) db.HabitConfigs.Add(request.Config.ToRow());
        foreach (var field in request.Metrics) db.Elements.Add(OldComposition.ToElement(field).ToRow(request.Node.Id));
        if (request.Goal is not null) db.Goals.Add(request.Goal);
        var content = await ContentSettler.OpenAsync(db, clock, request.Node.Id, ct);
        if (request.Config is { } config) content.Timer = (config.HasIntegratedTimer, config.TimerMode);
        foreach (var interval in request.Segments ?? []) content.AddInterval(interval);
        await content.SettleAsync(ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        eventBus.Publish(new HabitCreatedPayload(request.Node.Id));
        return request.Node.Id;
    }
}
