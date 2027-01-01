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
        await db.CompletionValues.CountAsync(v => v.ElementId == id, ct),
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
        foreach (var goal in goals.Where(g => !g.IsClosed)) (goal.IsClosed, goal.ClosedAt) = (true, clock.UtcNow.UtcDateTime);

        var keep = goals.Count > 0
            || await db.CompletionValues.AnyAsync(v => v.ElementId == element.Id, ct)
            || await db.ChartSeries.IgnoreQueryFilters().AnyAsync(s => s.ElementId == element.Id, ct)
            || await db.AppSettings.AnyAsync(s => s.Key == SyncService.JoinedSettingKey && s.Value == "true", ct);
        if (keep) element.RemovedAt = clock.UtcNow.UtcDateTime;
        else db.Elements.Remove(element);
    }
}
