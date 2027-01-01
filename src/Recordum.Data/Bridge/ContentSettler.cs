using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Enums;
using Recordum.Core.Models;
using Recordum.Data.Services;

namespace Recordum.Data.Bridge;

/// <summary>Tiene il contenuto in pari con quello che dicono il tipo, il cronometro e i campi di oggi (piano, D1). Si apre <b>prima</b> di cambiare qualcosa,
/// così sa che cosa non era un campo; <see cref="SettleAsync"/> si chiama prima di salvare.</summary>
internal sealed class ContentSettler
{
    private readonly RecordumDbContext _db;
    private readonly IClock _clock;
    private readonly Guid _habitNodeId;

    /// <summary>Gli elementi che le schermate di oggi non mostrano come campi: il tempo della sessione, «+1», il testo, l'orologio.</summary>
    private readonly HashSet<Guid> _unseen;

    private ContentSettler(RecordumDbContext db, IClock clock, Guid habitNodeId)
    {
        (_db, _clock, _habitNodeId) = (db, clock, habitNodeId);
        var seen = Node?.HabitType is { } type ? OldComposition.FieldsOf(type, Now()).Select(e => e.Id).ToHashSet() : [];
        _unseen = [.. Active.Select(e => e.Id).Where(id => !seen.Contains(id))];
    }

    public static async Task<ContentSettler> OpenAsync(RecordumDbContext db, IClock clock, Guid habitNodeId, CancellationToken ct)
    {
        await db.HabitNodes.IgnoreQueryFilters().Where(n => n.Id == habitNodeId).LoadAsync(ct);
        await db.HabitConfigs.Where(c => c.HabitNodeId == habitNodeId).LoadAsync(ct);
        await db.Elements.Where(e => e.HabitNodeId == habitNodeId).LoadAsync(ct);
        await db.SegmentDefinitions.Where(s => s.HabitNodeId == habitNodeId).LoadAsync(ct);
        return new ContentSettler(db, clock, habitNodeId);
    }

    public async Task SettleAsync(CancellationToken ct)
    {
        if (Node is not { NodeType: NodeType.Habit, HabitType: { } type }) return;
        var active = Active.ToList();
        var fields = active.Where(e => !_unseen.Contains(e.Id)).ToList();
        var wanted = OldComposition.ToContent(type, Config?.ToOld(), [.. fields.Select(e => OldFields.ToField(e, null))], [.. Segments.Select(BridgeMaps.ToOld)], "Giro", Guid.NewGuid).Loose;

        var kept = wanted.Select(e => e.Id).ToHashSet();
        foreach (var spec in wanted.Where(w => fields.TrueForAll(f => f.Id != w.Id))) kept.Add(Find(spec, active).Id);
        foreach (var element in active.Where(e => !kept.Contains(e.Id))) await ElementRemoval.RemoveAsync(_db, _clock, element, ct);
    }

    /// <summary>L'elemento che c'è già, o quello tolto per ultimo, che torna coi suoi valori; se no uno nuovo.</summary>
    private Element Find(ElementSpec spec, List<Element> active)
    {
        if (active.Find(e => _unseen.Contains(e.Id) && IsLike(e, spec)) is { } here)
        {
            here.SortOrder = spec.SortOrder;   // il tempo della sessione viene prima dei campi, anche di quello appena aggiunto
            return here;
        }
        if (Own.Where(e => e.RemovedAt is not null && IsLike(e, spec)).MaxBy(e => e.RemovedAt) is { } gone)
        {
            (gone.RemovedAt, gone.SortOrder) = (null, spec.SortOrder);
            return gone;
        }
        var born = spec.ToRow(_habitNodeId);
        _db.Elements.Add(born);
        return born;
    }

    private static bool IsLike(Element element, ElementSpec spec) =>
        element.Kind == spec.Kind && element.IsCounted == spec.IsCounted && (element.Kind != ElementKind.Time || element.UnitOfMeasureId is null);

    private HabitNode? Node => _db.HabitNodes.Local.FirstOrDefault(n => n.Id == _habitNodeId);

    private HabitConfig? Config => _db.HabitConfigs.Local.FirstOrDefault(c => c.HabitNodeId == _habitNodeId);

    private IEnumerable<SegmentDefinition> Segments => _db.SegmentDefinitions.Local.Where(s => s.HabitNodeId == _habitNodeId);

    private IEnumerable<Element> Own => _db.Elements.Local.Where(e => e.HabitNodeId == _habitNodeId);

    private IEnumerable<Element> Active => Own.Where(e => e.RemovedAt is null);

    private HabitContent Now() => new([.. Active.Select(e => e.ToSpec())], []);
}
