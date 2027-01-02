using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Data.Sync;

namespace Recordum.Data.Services;

/// <summary>Togliere un elemento, in un posto solo (spec §4.2.4). Chi chiama salva.</summary>
internal static class ElementRemoval
{
    public static async Task<ElementUsage> UsageAsync(RecordumDbContext db, Guid id, CancellationToken ct) => new(
        await db.CompletionValues.CountAsync(v => v.ElementId == id, ct) + await TextsOf(db, id).CountAsync(ct),
        await db.Goals.AnyAsync(g => g.ElementId == id && !g.IsClosed, ct),
        await db.ChartSeries.CountAsync(s => s.ElementId == id, ct));

    /// <summary>Usato, sparisce dalla pagina e basta: i valori e le linee dei grafici restano, l'obiettivo che lo conta si chiude. Mai usato, la riga va via;
    /// non con «Unisci» collegato, perché un altro dispositivo può averci già registrato sopra.</summary>
    public static async Task RemoveAsync(RecordumDbContext db, IClock clock, Element element, CancellationToken ct)
    {
        if (db.Entry(element).State == EntityState.Added)
        {
            db.Elements.Remove(element);
            return;
        }

        var goals = await db.Goals.Where(g => g.ElementId == element.Id).ToListAsync(ct);
        Close(goals, clock);

        var keep = goals.Count > 0
            || await db.CompletionValues.AnyAsync(v => v.ElementId == element.Id, ct)
            || await TextsOf(db, element.Id).AnyAsync(ct)
            || await db.ChartSeries.IgnoreQueryFilters().AnyAsync(s => s.ElementId == element.Id, ct)
            || await TimerRows.MeasuresAsync(db, element.Id, ct)
            || await JoinedAsync(db, ct);
        if (keep) element.RemovedAt = clock.UtcNow.UtcDateTime;
        else db.Elements.Remove(element);
    }

    /// <summary>Un blocco esce da un'abitudine, e gli obiettivi che qui lo contavano si chiudono. Resta la sua definizione, e il legame che dice che c'era stato;
    /// vuoto e mai usato, se ne va tutto.</summary>
    /// <param name="link">Col suo blocco e i suoi elementi caricati.</param>
    public static async Task RemoveAsync(RecordumDbContext db, IClock clock, HabitBlock link, CancellationToken ct)
    {
        var elements = db.Elements.Local.Where(e => e.BlockId == link.BlockId).ToList();
        var justBorn = db.Entry(link.Block).State == EntityState.Added;
        var goals = await db.Goals.Where(g => g.BlockId == link.BlockId || g.Element!.BlockId == link.BlockId).ToListAsync(ct);
        Close(goals.Where(g => g.HabitNodeId == link.HabitNodeId), clock);
        if (!justBorn && (elements.Count > 0 || goals.Count > 0
            || await db.CompletionRounds.AnyAsync(r => r.BlockId == link.BlockId, ct)
            || await db.HabitBlocks.AnyAsync(l => l.BlockId == link.BlockId && l.HabitNodeId != link.HabitNodeId, ct)
            || await db.ChartSeries.IgnoreQueryFilters().AnyAsync(s => s.BlockId == link.BlockId, ct)
            || await JoinedAsync(db, ct)))
        {
            link.RemovedAt = clock.UtcNow.UtcDateTime;
            return;
        }
        db.Elements.RemoveRange(elements);
        db.HabitBlocks.Remove(link);
        db.Blocks.Remove(link.Block);
    }

    /// <summary>Qualcosa parla del blocco o di un suo elemento, o un altro dispositivo potrebbe averlo usato: cancellarlo romperebbe un totale.</summary>
    public static async Task<bool> IsMentionedAsync(RecordumDbContext db, Guid blockId, CancellationToken ct) =>
        await db.CompletionRounds.AnyAsync(r => r.BlockId == blockId, ct)
        || await db.Goals.AnyAsync(g => g.BlockId == blockId || g.Element!.BlockId == blockId, ct)
        || await db.ChartSeries.AnyAsync(s => s.BlockId == blockId || s.Element!.BlockId == blockId, ct)
        || await JoinedAsync(db, ct);

    private static void Close(IEnumerable<Goal> goals, IClock clock)
    {
        foreach (var goal in goals.Where(g => !g.IsClosed)) (goal.IsClosed, goal.ClosedAt) = (true, clock.UtcNow.UtcDateTime);
    }

    private static IQueryable<Note> TextsOf(RecordumDbContext db, Guid id) => db.Notes.Where(n => n.ElementId == id && n.CompletionId != null);

    private static Task<bool> JoinedAsync(RecordumDbContext db, CancellationToken ct) =>
        db.AppSettings.AnyAsync(s => s.Key == SyncService.JoinedSettingKey && s.Value == "true", ct);
}
