using Microsoft.EntityFrameworkCore;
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

    /// <summary>Lo stesso contenuto di un'abitudine, con un elemento sciolto in più.</summary>
    public ContentRows With(Element loose) => new([.. Loose(loose.HabitNodeId!.Value), loose], Blocks(loose.HabitNodeId.Value));

    /// <summary>Quello che c'è adesso, senza ciò che è stato tolto.</summary>
    public HabitContent Now(Guid habitNodeId) => new(
        ElementMaps.Specs(Loose(habitNodeId)),
        [.. Blocks(habitNodeId).Where(l => l.RemovedAt is null).OrderBy(l => l.SortOrder).ThenBy(l => l.BlockId).Select(l => l.ToSpec())]);
}
