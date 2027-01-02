using Recordum.Core.Content;
using Recordum.Core.Models;
using Recordum.Core.Services;

namespace Recordum.Data.Services;

/// <summary>Fra la riga di un elemento e la sua descrizione, nei due versi.</summary>
internal static class ElementMaps
{
    /// <param name="unit">L'unità, se chi legge l'ha caricata: dice se i valori si sommano.</param>
    public static ElementSpec ToSpec(this Element row, UnitOfMeasure? unit = null) => new(row.Id, row.Kind, row.SortOrder)
    {
        Name = row.Name,
        UnitId = row.UnitOfMeasureId,
        UnitNature = (unit ?? row.UnitOfMeasure) is { } u ? MeasureRules.Of(row.Kind, u) : null,
        ScaleId = row.ScaleTemplateId,
        Look = row.Look,
        IsCounted = row.IsCounted,
        Step = row.Step,
        HasDecimals = row.HasDecimals,
        OriginId = row.OriginElementId,
    };

    /// <summary>Gli elementi che ci sono, in ordine: quelli tolti no.</summary>
    public static IReadOnlyList<ElementSpec> Specs(IEnumerable<Element> rows) =>
        [.. rows.Where(e => e.RemovedAt is null).OrderBy(e => e.SortOrder).ThenBy(e => e.Id).Select(e => e.ToSpec())];

    public static BlockSpec ToSpec(this Block row, int sortOrder) => new(row.Id, row.Name, row.RepeatKind, row.RepeatCount, sortOrder, Specs(row.Elements));

    public static BlockSpec ToSpec(this HabitBlock row) => row.Block.ToSpec(row.SortOrder);

    public static Element ToRow(this ElementSpec spec, Guid habitNodeId)
    {
        var row = new Element { Id = spec.Id, HabitNodeId = habitNodeId };
        spec.CopyTo(row);
        return row;
    }

    /// <summary>Tutto tranne l'id e di chi è.</summary>
    public static void CopyTo(this ElementSpec spec, Element row)
    {
        row.Name = spec.Name;
        row.Kind = spec.Kind;
        row.UnitOfMeasureId = spec.UnitId;
        row.ScaleTemplateId = spec.ScaleId;
        row.Look = spec.Look;
        row.IsCounted = spec.IsCounted;
        row.Step = spec.Step;
        row.HasDecimals = spec.HasDecimals;
        row.SortOrder = spec.SortOrder;
        row.OriginElementId = spec.OriginId;
    }
}
