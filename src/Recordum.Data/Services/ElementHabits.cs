using Recordum.Core.Models;

namespace Recordum.Data.Services;

internal static class ElementHabits
{
    /// <summary>Le abitudini in cui questi elementi si segnano: la loro, o tutte quelle che usano il loro blocco.</summary>
    public static IQueryable<Guid> HabitsOf(this RecordumDbContext db, IQueryable<Element> elements) =>
        elements.Where(e => e.HabitNodeId != null).Select(e => e.HabitNodeId!.Value)
            .Union(db.HabitBlocks.Where(l => l.RemovedAt == null && elements.Any(e => e.BlockId == l.BlockId)).Select(l => l.HabitNodeId));
}
