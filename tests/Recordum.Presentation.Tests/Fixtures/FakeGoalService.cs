using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeGoalService : IGoalService
{
    public Dictionary<Guid, Goal> Store { get; } = new();
    public Exception? NextException { get; set; }

    /// <summary>Da dove si conta quanto si è fatto; senza, sempre zero.</summary>
    public FakeCompletionService? Records { get; set; }
    public DayBoundary Day { get; set; } = DayBoundary.Utc;

    /// <summary>Come il servizio vero, che però i giri di un blocco li conta nel database (<c>GoalsAndLinesTests</c>).</summary>
    public async ValueTask<decimal> ProgressAsync(Goal goal, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        if (Records is null) return 0m;
        var (from, toExclusive) = Day.RangeOf(first, last);
        var list = await Records.ListByHabitAsync(goal.HabitNodeId, from, toExclusive.AddMilliseconds(-1), take: null, ct);
        return goal.ElementId is not { } element ? list.Count
            : list.SelectMany(c => c.Values).Where(v => v.MetricDefinitionId == element).Sum(v => v.ValueDecimal ?? (decimal?)v.ValueInteger ?? (decimal?)v.ValueSeconds ?? 0m);
    }

    /// <summary>Le scritture dell'obiettivo aspettano qui: per provare che cosa succede fra un gesto e il suo salvataggio.</summary>
    public Task Gate { get; set; } = Task.CompletedTask;
    public int Waiting { get; private set; }

    private async Task PassGateAsync()
    {
        Waiting++;
        await Gate;
        Waiting--;
    }

    public ValueTask<Guid> CreateAsync(Goal draft, CancellationToken ct = default)
    {
        Throw();
        if (draft.Id == Guid.Empty) draft.Id = Guid.NewGuid();
        Store[draft.Id] = draft;
        return new(draft.Id);
    }

    public ValueTask UpdateAsync(Guid id, Action<Goal> mutate, CancellationToken ct = default)
    {
        Throw();
        if (Store.TryGetValue(id, out var g)) mutate(g);
        return ValueTask.CompletedTask;
    }

    public ValueTask CloseAsync(Guid id, CancellationToken ct = default)
    {
        Throw();
        if (Store.TryGetValue(id, out var g)) { g.IsClosed = true; g.ClosedAt = DateTime.UtcNow; }
        return ValueTask.CompletedTask;
    }

    public ValueTask DeleteAsync(Guid id, CancellationToken ct = default)
    {
        Throw();
        Store.Remove(id);
        return ValueTask.CompletedTask;
    }

    public ValueTask<IReadOnlyList<Goal>> ListByHabitAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        Throw();
        return new(Store.Values.Where(g => g.HabitNodeId == habitNodeId).ToList());
    }

    public ValueTask<Goal?> GetActiveAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        Throw();
        return new(Store.Values.FirstOrDefault(g => g.HabitNodeId == habitNodeId && !g.IsClosed));
    }

    public async ValueTask UpsertActiveAsync(Guid habitNodeId, Action<Goal> mutate, CancellationToken ct = default)
    {
        Throw();
        await PassGateAsync();
        var g = Store.Values.FirstOrDefault(x => x.HabitNodeId == habitNodeId && !x.IsClosed);
        if (g is null)
        {
            g = new Goal { Id = Guid.NewGuid(), HabitNodeId = habitNodeId };
            Store[g.Id] = g;
        }
        mutate(g);
    }

    public async ValueTask RemoveActiveAsync(Guid habitNodeId, CancellationToken ct = default)
    {
        Throw();
        await PassGateAsync();
        foreach (var g in Store.Values.Where(x => x.HabitNodeId == habitNodeId && !x.IsClosed).ToList()) Store.Remove(g.Id);
    }

    private void Throw()
    {
        if (NextException is { } e) { NextException = null; throw e; }
    }
}
