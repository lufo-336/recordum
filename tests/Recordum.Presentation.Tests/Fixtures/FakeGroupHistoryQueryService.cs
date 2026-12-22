using System.Collections.Immutable;
using Recordum.Core.Abstractions.Services;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeGroupHistoryQueryService : IGroupHistoryQueryService
{
    public List<GroupChildHistory> Children { get; } = [];
    public List<(DateOnly From, DateOnly To)> Calls { get; } = [];

    public ValueTask<IReadOnlyList<GroupChildHistory>> GetAsync(
        Guid groupId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        Calls.Add((from, to));
        // Come quello vero: solo i giorni della finestra chiesta.
        return new([.. Children.Select(c => c with
        {
            Scheduled = c.Scheduled.Where(d => d >= from && d <= to).ToImmutableHashSet(),
            Done = c.Done.Where(d => d >= from && d <= to).ToImmutableHashSet(),
        })]);
    }

    /// <summary>Il prossimo elenco si legge subito ma arriva solo quando questa finisce.</summary>
    public Task? NextListWaits { get; set; }

    /// <summary>Chi sta più in giù della prima fila è nel sottogruppo «Sera».</summary>
    public async ValueTask<IReadOnlyList<GroupHabit>> ListHabitsAsync(Guid groupId, CancellationToken ct = default)
    {
        IReadOnlyList<GroupHabit> list = [.. Children.Select(c => new GroupHabit(c.HabitNodeId, c.Name, c.ColorHex, c.Depth > 0 ? "Sera" : null, c.IsFree))];
        (var wait, NextListWaits) = (NextListWaits, null);
        if (wait is not null) await wait;
        return list;
    }
}
