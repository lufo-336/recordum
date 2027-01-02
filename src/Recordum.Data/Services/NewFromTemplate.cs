using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Core.Services;
using Recordum.Core.Templates;

namespace Recordum.Data.Services;

/// <summary>Un modello diventa abitudini, tutte nel contesto e nessuna salvata: così o nascono tutte o non ne nasce nessuna.</summary>
internal sealed class NewFromTemplate
{
    private readonly RecordumDbContext _db;
    private readonly TemplatePayload _payload;
    private readonly Dictionary<string, UnitOfMeasure> _units;
    private readonly Dictionary<string, Guid> _scales;

    private NewFromTemplate(RecordumDbContext db, TemplatePayload payload, Dictionary<string, UnitOfMeasure> units, Dictionary<string, Guid> scales) =>
        (_db, _payload, _units, _scales) = (db, payload, units, scales);

    /// <summary>I nodi nati, il primo è la radice.</summary>
    public List<Guid> Born { get; } = [];

    /// <summary>Le unità e le scale che l'archivio non ha nascono qui. Un codice che c'è già vince sulla definizione del modello: usarlo due volte non fa
    /// «tazze, tazze-2, tazze-3», e non ridefinisce un'unità ufficiale.</summary>
    public static async Task<NewFromTemplate> OpenAsync(RecordumDbContext db, TemplatePayload payload, CancellationToken ct)
    {
        var units = await db.UnitsOfMeasure.ToDictionaryAsync(u => u.Code, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var u in payload.Units.Where(u => !units.ContainsKey(u.Code)))
        {
            var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Code = u.Code, Name = u.Name, Symbol = u.Symbol, Nature = u.Nature };
            db.UnitsOfMeasure.Add(unit);
            units.Add(unit.Code, unit);
        }

        var scales = await db.ScaleTemplates.ToDictionaryAsync(s => s.Code, s => s.Id, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var s in payload.Scales.Where(s => !scales.ContainsKey(s.Code)))
        {
            var scale = new ScaleTemplate { Id = Guid.NewGuid(), Code = s.Code, Name = s.Name, MinValue = s.MinValue, MaxValue = s.MaxValue, Precision = s.Precision };
            db.ScaleTemplates.Add(scale);
            await ScaleAnchorTags.BuildAsync(db, scale.Id, s.Anchors.Select(a => new Core.Abstractions.Services.ScaleAnchorDraft(a.Value, a.Label)), ct);
            scales.Add(scale.Code, scale.Id);
        }
        return new NewFromTemplate(db, payload, units, scales);
    }

    /// <returns>Le abitudini nate, in ordine d'albero.</returns>
    public async Task<IReadOnlyList<Guid>> AddAsync(TemplateNode node, string name, string? description, Guid? parentId, int sortOrder, CancellationToken ct)
    {
        var row = new HabitNode
        {
            Id = Guid.NewGuid(), ParentId = parentId, SortOrder = sortOrder, Name = name, Description = description, NodeType = node.IsGroup ? NodeType.Group : NodeType.Habit,
            Color = string.IsNullOrWhiteSpace(node.Color) ? "#808080" : node.Color, Icon = node.Icon, ResetTime = node.ResetTime,
            UiPrefsJson = node.Prefs is { } prefs ? HabitUiPrefsJson.Serialize(prefs) : null,
        };
        _db.HabitNodes.Add(row);
        Born.Add(row.Id);
        if (node.Children is not { } children)
        {
            await FillAsync(row, node, ct);
            return [row.Id];
        }

        var habits = new List<Guid>();
        foreach (var (i, child) in children.Index()) habits.AddRange(await AddAsync(child, child.Name, child.Description, row.Id, i, ct));
        if (node.Goal is { } goal) AddGoal(row, goal, null, goal.Habits is { } places ? GroupGoalRule.WriteHabits([.. places.Where(p => p >= 0 && p < habits.Count).Select(p => habits[p])]) : null);
        return habits;
    }

    private async Task FillAsync(HabitNode row, TemplateNode node, CancellationToken ct)
    {
        var ids = node.Elements.ToDictionary(e => e.Id, _ => Guid.NewGuid());   // ogni abitudine ha i suoi elementi sciolti
        UnitOfMeasure? Unit(string code) => _units.GetValueOrDefault(code);
        Guid? Scale(string code) => _scales.TryGetValue(code, out var id) ? id : null;
        var wanted = _payload.ContentOf(node, Unit, Scale);
        var content = await NewContent.AddAsync(_db, row.Id, wanted with { Loose = [.. wanted.Loose.Select(e => e with { Id = ids[e.Id] })] }, ct);
        row.HabitType = Core.Bridge.OldComposition.TypeOf(content);

        var config = new HabitConfig { Id = Guid.NewGuid(), HabitNodeId = row.Id };
        node.Rules?.CopyTo(config);
        ScheduleCheck.Settle(config);
        _db.HabitConfigs.Add(config);

        if (node.Goal is not { } goal) return;
        var counted = goal.ElementId is { } element ? ids.TryGetValue(element, out var own) ? own : element : (Guid?)null;
        if (content.Has(counted, goal.BlockId)) AddGoal(row, goal, counted, null);
    }

    private void AddGoal(HabitNode row, TemplateGoal goal, Guid? elementId, string? countedHabitsJson) => _db.Goals.Add(new Goal
    {
        Id = Guid.NewGuid(), HabitNodeId = row.Id, Name = string.IsNullOrWhiteSpace(goal.Name) ? row.Name : goal.Name, ElementId = elementId, BlockId = goal.BlockId,
        TargetValue = goal.Target, PeriodType = goal.Period, RollingDays = goal.RollingDays, RequiredCount = goal.Required, CountedHabitsJson = countedHabitsJson,
    });
}
