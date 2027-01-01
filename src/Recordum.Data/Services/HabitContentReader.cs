using Microsoft.EntityFrameworkCore;
using Recordum.Core.Content;
using Recordum.Core.Enums;

namespace Recordum.Data.Services;

/// <summary>Di che cosa sono fatte le abitudini, letto dal database.</summary>
internal static class HabitContentReader
{
    public static async Task<Dictionary<Guid, HabitContent>> LoadAsync(RecordumDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var elements = await db.Elements.AsNoTracking().Include(e => e.UnitOfMeasure)
            .Where(e => e.RemovedAt == null && e.HabitNodeId != null && ids.Contains(e.HabitNodeId.Value))
            .ToListAsync(ct);
        // Fino al Task 10 i giri stanno ancora in segment_definitions: qui si leggono già come il blocco che diventeranno.
        var times = await (from s in db.SegmentDefinitions.AsNoTracking()
                           join c in db.HabitConfigs on s.HabitNodeId equals c.HabitNodeId
                           where ids.Contains(s.HabitNodeId) && c.HasIntegratedTimer && c.TimerMode == TimerMode.Session
                           select s).ToListAsync(ct);
        var loose = elements.ToLookup(e => e.HabitNodeId!.Value);
        var rounds = times.ToLookup(s => s.HabitNodeId);
        return ids.Distinct().ToDictionary(id => id, id => new HabitContent(
            [.. loose[id].OrderBy(e => e.SortOrder).ThenBy(e => e.Id).Select(e => e.ToSpec())],
            !rounds.Contains(id) ? [] :
            [
                new BlockSpec(id, "Giro", BlockRepeat.Free, null, loose[id].Select(e => e.SortOrder).DefaultIfEmpty(0).Min() - 1,
                    [.. rounds[id].OrderBy(s => s.SortOrder).Select(s => new ElementSpec(s.Id, ElementKind.Time, s.SortOrder) { Name = s.Name })]),
            ]));
    }
}
