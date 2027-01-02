using Microsoft.EntityFrameworkCore;

namespace Recordum.Data.Services;

/// <summary>Da dove viene un elemento, o un blocco, che è stato staccato: l'unico posto che segue le origini. Dentro un'abitudine lui e le sue origini si
/// leggono come una misura sola (spec §4.2.3); nei totali fra abitudini no.</summary>
internal static class ElementLineage
{
    private sealed record Link(Guid Id, Guid Origin);

    /// <returns>Per ogni elemento, lui e le sue origini.</returns>
    public static Task<IReadOnlyDictionary<Guid, HashSet<Guid>>> ResolveAsync(RecordumDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct) => FollowAsync(ids,
        some => db.Elements.AsNoTracking().Where(e => some.Contains(e.Id) && e.OriginElementId != null).Select(e => new Link(e.Id, e.OriginElementId!.Value)).ToListAsync(ct));

    /// <returns>Per ogni blocco, lui e le sue origini.</returns>
    public static Task<IReadOnlyDictionary<Guid, HashSet<Guid>>> ResolveBlocksAsync(RecordumDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct) => FollowAsync(ids,
        some => db.Blocks.AsNoTracking().Where(b => some.Contains(b.Id) && b.OriginBlockId != null).Select(b => new Link(b.Id, b.OriginBlockId!.Value)).ToListAsync(ct));

    private static async Task<IReadOnlyDictionary<Guid, HashSet<Guid>>> FollowAsync(IReadOnlyCollection<Guid> ids, Func<HashSet<Guid>, Task<List<Link>>> read)
    {
        var origins = new Dictionary<Guid, Guid>();
        var seen = ids.ToHashSet();
        for (var some = seen.ToHashSet(); some.Count > 0;)
        {
            var links = await read(some).ConfigureAwait(false);
            foreach (var link in links) origins[link.Id] = link.Origin;
            some = [.. links.Select(l => l.Origin).Where(seen.Add)];
        }
        return ids.Distinct().ToDictionary(id => id, id =>
        {
            // «Unisci» può lasciare un anello: ci si ferma al primo già visto.
            HashSet<Guid> chain = [id];
            for (var at = id; origins.TryGetValue(at, out var origin) && chain.Add(origin);) at = origin;
            return chain;
        });
    }
}
