using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Formatting;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class UnitOfMeasureService(IDbContextFactory<RecordumDbContext> dbFactory, IEventBus eventBus) : IUnitOfMeasureService
{
    public async ValueTask<UnitOfMeasure> CreateAsync(string name, string? symbol, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var unit = new UnitOfMeasure
        {
            Id = Guid.NewGuid(),
            Code = ReferenceCodeSlug.From(name, await db.UnitsOfMeasure.Select(u => u.Code).ToListAsync(ct)),
            Name = Named(name),
            Symbol = Blank(symbol),
        };
        db.UnitsOfMeasure.Add(unit);
        await db.SaveChangesAsync(ct);
        return unit;
    }

    public async ValueTask UpdateAsync(Guid id, string name, string? symbol, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var unit = await db.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new InvalidOperationException("unit-missing");
        if (unit.IsOfficial) throw new InvalidOperationException("official");
        unit.Name = Named(name);
        unit.Symbol = Blank(symbol);
        await db.SaveChangesAsync(ct);
        // Come per le scale: l'elenco e le schede aperte la scrivono accanto ai valori, e si rileggono.
        foreach (var habitId in await db.Elements.Where(e => e.UnitOfMeasureId == id && e.HabitNodeId != null).Select(e => e.HabitNodeId!.Value).Distinct().ToListAsync(ct))
            eventBus.Publish(new HabitUpdatedPayload(habitId));
    }

    private static string Named(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new InvalidOperationException("name") : name.Trim();

    private static string? Blank(string? symbol) => string.IsNullOrWhiteSpace(symbol) ? null : symbol.Trim();
}
