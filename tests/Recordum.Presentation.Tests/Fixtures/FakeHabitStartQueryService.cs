using Recordum.Core.Abstractions.Services;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeHabitStartQueryService : IHabitStartQueryService
{
    public DateOnly? Start { get; set; }

    public Dictionary<Guid, DateOnly> PerHabit { get; } = [];

    public ValueTask<DateOnly> GetStartDayAsync(Guid habitNodeId, CancellationToken ct = default)
        => new(PerHabit.TryGetValue(habitNodeId, out var own) ? own : Start ?? DateOnly.FromDayNumber(0));
}
