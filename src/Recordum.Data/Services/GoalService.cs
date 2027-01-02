using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Recordum.Core.Abstractions;
using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Plugins.Contracts.Events;
using Recordum.Plugins.Contracts.Hosting;

namespace Recordum.Data.Services;

public sealed class GoalService(
    IDbContextFactory<RecordumDbContext> dbFactory,
    IClock clock,
    ILogger<GoalService> logger,
    IEventBus eventBus,
    IHabitSeriesQueryService series) : IGoalService
{
    public async ValueTask<Guid> CreateAsync(Goal draft, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        db.Goals.Add(draft);
        await db.SaveChangesAsync(ct);
        _ = logger;
        return draft.Id;
    }

    public async ValueTask UpdateAsync(Guid id, Action<Goal> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var g = await db.Goals.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null) return;
        mutate(g);
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask CloseAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var g = await db.Goals.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null) return;
        g.IsClosed = true;
        g.ClosedAt = clock.UtcNow.UtcDateTime;
        await db.SaveChangesAsync(ct);
    }

    public async ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Goals.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
    }

    public async ValueTask<IReadOnlyList<Goal>> ListByHabitAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Goals.AsNoTracking()
            .Where(g => g.HabitNodeId == habitNodeId)
            .OrderByDescending(g => g.CreatedAt)
            .ToListAsync(ct);
    }

    public async ValueTask<decimal> ProgressAsync(Goal goal, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(goal);
        var what = goal.ElementId is not null ? SeriesWhat.Measure : goal.BlockId is not null ? SeriesWhat.Rounds : SeriesWhat.Times;
        return (await series.GetAsync(goal.HabitNodeId, what, goal.ElementId ?? goal.BlockId, first, last, ct)).Sum(d => d.Sum);
    }

    public async ValueTask<Goal?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Goals.AsNoTracking()
            .Where(g => g.HabitNodeId == habitNodeId && !g.IsClosed)
            .OrderByDescending(g => g.CreatedAt)
            .FirstOrDefaultAsync(ct);
    }

    public async ValueTask UpsertActiveAsync(Guid habitNodeId, Action<Goal> mutate, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var goal = await db.Goals
            .Where(g => g.HabitNodeId == habitNodeId && !g.IsClosed)
            .OrderByDescending(g => g.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (goal is null)
        {
            goal = new Goal { Id = Guid.NewGuid(), HabitNodeId = habitNodeId };
            db.Goals.Add(goal);
        }
        mutate(goal);
        await db.SaveChangesAsync(ct);
        eventBus.Publish(new HabitUpdatedPayload(habitNodeId));   // l'obiettivo e' letto dalla fascia Oggi e dalla Cronologia aperte
    }

    public async ValueTask RemoveActiveAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        // Tutti gli aperti: se ne esistessero due, togliendo l'ultimo riapparirebbe quello di prima.
        var removed = await db.Goals.Where(g => g.HabitNodeId == habitNodeId && !g.IsClosed).ExecuteDeleteAsync(ct);
        if (removed > 0) eventBus.Publish(new HabitUpdatedPayload(habitNodeId));
    }
}
