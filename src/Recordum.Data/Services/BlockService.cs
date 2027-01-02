using Microsoft.EntityFrameworkCore;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Content;
using Recordum.Core.Errors;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class BlockService(IDbContextFactory<RecordumDbContext> dbFactory, IClock clock, IEventBus eventBus) : IBlockService
{
    public async ValueTask AddToHabitAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (!await db.HabitNodes.AnyAsync(n => n.Id == habitNodeId, ct)) throw new HabitNodeNotFoundException(habitNodeId);
        var block = await db.Blocks.Include(b => b.Elements).FirstOrDefaultAsync(b => b.Id == blockId && b.RemovedAt == null, ct) ?? throw Missing();
        var now = (await ContentRows.LoadAsync(db, [habitNodeId], ct)).Now(habitNodeId);
        var last = now.Loose.Select(e => e.SortOrder).Concat(now.Blocks.Select(b => b.SortOrder)).DefaultIfEmpty(-1).Max() + 1;
        if (ContentRules.Problems(now with { Blocks = [.. now.Blocks, block.ToSpec(last)] }) is { Count: > 0 } problems) throw new HabitContentException(habitNodeId, problems);

        var link = await db.HabitBlocks.FirstOrDefaultAsync(l => l.HabitNodeId == habitNodeId && l.BlockId == blockId, ct);
        if (link is null) db.HabitBlocks.Add(link = new HabitBlock { HabitNodeId = habitNodeId, BlockId = blockId });
        (link.SortOrder, link.RemovedAt) = (last, null);
        await SaveAsync(db, habitNodeId, ct);
    }

    public async ValueTask<Guid> DetachAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var link = await LinkAsync(db, habitNodeId, blockId, ct) ?? throw Missing();
        var copies = link.Block.Elements.Where(e => e.RemovedAt is null).ToDictionary(e => e.Id, e =>
        {
            var copy = new Element { Id = Guid.NewGuid() };
            (e.ToSpec() with { OriginId = e.Id }).CopyTo(copy);
            return copy;
        });
        var mine = new Block
        {
            Id = Guid.NewGuid(), Name = link.Block.Name, RepeatKind = link.Block.RepeatKind, RepeatCount = link.Block.RepeatCount, OriginBlockId = blockId, Elements = [.. copies.Values],
        };
        db.Blocks.Add(mine);
        db.HabitBlocks.Add(new HabitBlock { HabitNodeId = habitNodeId, BlockId = mine.Id, SortOrder = link.SortOrder });
        link.RemovedAt = clock.UtcNow.UtcDateTime;

        // Qui si continua da dove si era: passa tutto alla copia. Le linee «in tutte le abitudini» parlano del blocco di prima.
        var old = copies.Keys.ToList();
        foreach (var goal in await db.Goals.Where(g => g.HabitNodeId == habitNodeId && (g.BlockId == blockId || old.Contains(g.ElementId!.Value))).ToListAsync(ct))
            (goal.ElementId, goal.BlockId) = (Moved(goal.ElementId), goal.BlockId is null ? null : mine.Id);
        foreach (var line in await db.ChartSeries.Where(s => s.HabitNodeId == habitNodeId && (s.BlockId == blockId || old.Contains(s.ElementId!.Value))).ToListAsync(ct))
            (line.ElementId, line.BlockId) = (Moved(line.ElementId), line.BlockId is null ? null : mine.Id);
        if (await db.ActiveTimers.FirstOrDefaultAsync(t => t.HabitNodeId == habitNodeId, ct) is { } row)
        {
            var draft = await db.RecordDrafts.FirstOrDefaultAsync(d => d.HabitNodeId == habitNodeId, ct);
            var timer = TimerRows.Read(row, draft?.PayloadJson);
            TimerRows.Write(db, timer with { ElementId = Moved(timer.ElementId), Taken = [.. timer.Taken.Select(t => t with { Element = Moved(t.Element) })] }, row, draft);
        }
        await SaveAsync(db, habitNodeId, ct);
        return mine.Id;

        Guid? Moved(Guid? element) => element is { } id && copies.TryGetValue(id, out var copy) ? copy.Id : element;
    }

    public async ValueTask RemoveFromHabitAsync(Guid habitNodeId, Guid blockId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await LinkAsync(db, habitNodeId, blockId, ct) is not { } link) return;
        await ElementRemoval.RemoveAsync(db, clock, link, ct);
        await SaveAsync(db, habitNodeId, ct);
    }

    public async ValueTask<IReadOnlyList<LibraryBlock>> ListLibraryAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rows = await db.Blocks.AsNoTracking().Include(b => b.Elements).ThenInclude(e => e.UnitOfMeasure).Where(b => b.RemovedAt == null)
            .Select(b => new
            {
                Block = b,
                Habits = db.HabitBlocks.Count(l => l.BlockId == b.Id && l.RemovedAt == null && db.HabitNodes.Any(n => n.Id == l.HabitNodeId)),
                HasRecords = db.CompletionRounds.Any(r => r.BlockId == b.Id),
            })
            .ToListAsync(ct);
        return [.. rows.OrderBy(r => r.Block.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Block.Id).Select(r => new LibraryBlock(r.Block.ToSpec(0), r.Habits, r.HasRecords))];
    }

    public async ValueTask RemoveFromLibraryAsync(Guid blockId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await db.Blocks.Include(b => b.Elements).FirstOrDefaultAsync(b => b.Id == blockId && b.RemovedAt == null, ct) is not { } block) return;
        var links = await db.HabitBlocks.Where(l => l.BlockId == blockId).ToListAsync(ct);
        var used = links.Where(l => l.RemovedAt is null).Select(l => l.HabitNodeId).ToList();
        if (await db.HabitNodes.AnyAsync(n => used.Contains(n.Id), ct)) throw new InvalidOperationException("block-in-use");

        // Chi è nel cestino può tornare, e deve ritrovarlo.
        if (used.Count > 0 || await ElementRemoval.IsMentionedAsync(db, blockId, ct)) block.RemovedAt = clock.UtcNow.UtcDateTime;
        else
        {
            db.HabitBlocks.RemoveRange(links);
            db.Elements.RemoveRange(block.Elements);
            db.Blocks.Remove(block);
        }
        await db.SaveChangesAsync(ct);
    }

    private static Task<HabitBlock?> LinkAsync(RecordumDbContext db, Guid habitNodeId, Guid blockId, CancellationToken ct) => db.HabitBlocks.Include(l => l.Block).ThenInclude(b => b.Elements)
        .FirstOrDefaultAsync(l => l.HabitNodeId == habitNodeId && l.BlockId == blockId && l.RemovedAt == null, ct);

    private static InvalidOperationException Missing() => new("block-missing");

    private async Task SaveAsync(RecordumDbContext db, Guid habitNodeId, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new HabitUpdatedPayload(habitNodeId));
    }
}
