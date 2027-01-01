using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Data.Services;
using Old = Recordum.Core.Bridge;

namespace Recordum.Data.Bridge;

/// <summary>Gli elementi che le schermate di oggi mostrano come campi.</summary>
internal static class OldFields
{
    /// <summary>In ordine, con la loro unità. Un'abitudine senza campi non c'è.</summary>
    /// <param name="ids">Null = tutte le abitudini.</param>
    /// <param name="includeRemoved">In coda anche quelli tolti: servono a leggere le registrazioni di prima.</param>
    public static async Task<Dictionary<Guid, List<Old.MetricDefinition>>> LoadAsync(
        RecordumDbContext db, IReadOnlyCollection<Guid>? ids, bool includeRemoved, CancellationToken ct)
    {
        var query = db.Elements.AsNoTracking().IgnoreQueryFilters().Where(e => e.HabitNodeId != null);
        if (ids is not null) query = query.Where(e => ids.Contains(e.HabitNodeId!.Value));
        if (!includeRemoved) query = query.Where(e => e.RemovedAt == null);
        var rows = await query.Select(e => new { Element = e, Unit = e.UnitOfMeasure, Type = e.HabitNode!.HabitType }).ToListAsync(ct);

        var found = new Dictionary<Guid, List<Old.MetricDefinition>>();
        foreach (var habit in rows.GroupBy(r => r.Element.HabitNodeId!.Value))
        {
            var byId = habit.ToDictionary(r => r.Element.Id);
            var here = habit.Where(r => r.Element.RemovedAt is null).OrderBy(r => r.Element.SortOrder).ThenBy(r => r.Element.Id).Select(r => r.Element.ToSpec(r.Unit));
            var fields = habit.First().Type is { } type ? OldComposition.FieldsOf(type, new HabitContent([.. here], [])) : [];
            var gone = habit.Where(r => r.Element.RemovedAt is not null && WasField(r.Element)).OrderBy(r => r.Element.SortOrder).ThenBy(r => r.Element.Id).Select(r => r.Element.ToSpec(r.Unit));
            List<Old.MetricDefinition> list = [.. fields.Concat(gone).Select(e => ToField(byId[e.Id].Element, byId[e.Id].Unit))];
            if (list.Count > 0) found[habit.Key] = list;
        }
        return found;
    }

    /// <param name="type">Il nome di un <see cref="MetricType"/>, come sta scritto in un modello; se non si capisce è un numero intero.</param>
    public static Element NewElement(Guid habitNodeId, string name, string? type, Guid? unitId, Guid? scaleId, int sortOrder) => OldComposition.ToElement(new Old.MetricDefinition
    {
        Id = Guid.NewGuid(), Name = name, Type = Enum.TryParse<MetricType>(type, ignoreCase: true, out var found) ? found : MetricType.Integer,
        UnitOfMeasureId = unitId, ScaleTemplateId = scaleId, SortOrder = sortOrder,
    }).ToRow(habitNodeId);

    public static Old.MetricDefinition ToField(Element element, UnitOfMeasure? unit)
    {
        var field = OldComposition.ToField(element.HabitNodeId ?? Guid.Empty, element.ToSpec(unit));
        field.UnitOfMeasure = unit;
        field.UpdatedAtMs = element.UpdatedAtMs;
        return field;
    }

    /// <summary>Il tempo di una sessione, la quantità di «+1» e l'orologio non sono mai stati campi: non hanno un nome.</summary>
    private static bool WasField(Element element) => element.Name is not null;
}
