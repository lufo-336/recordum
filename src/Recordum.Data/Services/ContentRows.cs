using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Content;
using Recordum.Core.Models;

namespace Recordum.Data.Services;

/// <summary>Di che cosa sono fatte le abitudini, letto dal database: le righe, comprese quelle tolte.</summary>
internal sealed class ContentRows
{
    private readonly ILookup<Guid, Element> _loose;
    private readonly ILookup<Guid, HabitBlock> _blocks;

    public ContentRows(IEnumerable<Element> loose, IEnumerable<HabitBlock> blocks)
    {
        _loose = loose.ToLookup(e => e.HabitNodeId!.Value);
        _blocks = blocks.ToLookup(l => l.HabitNodeId);
    }

    /// <param name="ids">Null = tutte le abitudini, anche quelle nel cestino.</param>
    public static async Task<ContentRows> LoadAsync(RecordumDbContext db, IReadOnlyCollection<Guid>? ids, CancellationToken ct)
    {
        var loose = db.Elements.AsNoTracking().Include(e => e.UnitOfMeasure).Where(e => e.HabitNodeId != null);
        var blocks = db.HabitBlocks.AsNoTracking().IgnoreQueryFilters().Include(l => l.Block).ThenInclude(b => b.Elements).ThenInclude(e => e.UnitOfMeasure).AsQueryable();
        if (ids is not null)
        {
            loose = loose.Where(e => ids.Contains(e.HabitNodeId!.Value));
            blocks = blocks.Where(l => ids.Contains(l.HabitNodeId));
        }
        return new ContentRows(await loose.ToListAsync(ct), await blocks.ToListAsync(ct));
    }

    public IEnumerable<Guid> Habits => _loose.Select(h => h.Key).Union(_blocks.Select(h => h.Key));

    public IEnumerable<Element> Loose(Guid habitNodeId) => _loose[habitNodeId];

    public IEnumerable<HabitBlock> Blocks(Guid habitNodeId) => _blocks[habitNodeId];

    /// <summary>Un Tempo dell'abitudine, sciolto o di un blocco, anche tolto. Null se non è suo o non è un Tempo.</summary>
    public Element? Time(Guid habitNodeId, Guid elementId) =>
        Loose(habitNodeId).Concat(Blocks(habitNodeId).SelectMany(l => l.Block.Elements)).FirstOrDefault(e => e.Id == elementId && e.Kind == ElementKind.Time);

    /// <summary>Il tempo della sessione, cioè quello senza unità; se le sessioni sono state tolte, l'ultimo che c'era.</summary>
    public Element? SessionTime(Guid habitNodeId) => Loose(habitNodeId).Where(e => e is { Kind: ElementKind.Time, UnitOfMeasureId: null })
        .OrderBy(e => e.RemovedAt is not null).ThenByDescending(e => e.RemovedAt).FirstOrDefault();

    /// <summary>Quello in cui si stava scrivendo o misurando è stato tolto nel frattempo: ciò che c'è si tiene, in un elemento già tolto, e la pagina
    /// dell'abitudine non cambia.</summary>
    /// <returns>Anche il contenuto di quell'abitudine, con l'elemento in più.</returns>
    public (ContentRows Content, Element Aside) WithAside(RecordumDbContext db, IClock clock, Guid habitNodeId, ElementKind kind)
    {
        var element = new Element { Id = Guid.NewGuid(), HabitNodeId = habitNodeId, Kind = kind, RemovedAt = clock.UtcNow.UtcDateTime };
        db.Elements.Add(element);
        return (new ContentRows([.. Loose(habitNodeId), element], Blocks(habitNodeId)), element);
    }

    /// <summary>Quello che c'è adesso, senza ciò che è stato tolto.</summary>
    public HabitContent Now(Guid habitNodeId) => new(
        ElementMaps.Specs(Loose(habitNodeId)),
        [.. Blocks(habitNodeId).Where(l => l.RemovedAt is null).OrderBy(l => l.SortOrder).ThenBy(l => l.BlockId).Select(l => l.ToSpec())]);
}
