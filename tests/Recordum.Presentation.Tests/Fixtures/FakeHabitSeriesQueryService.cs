using Recordum.Core.Abstractions.Services;
using Recordum.Core.Services;

namespace Recordum.Presentation.Tests.Fixtures;

public sealed class FakeHabitSeriesQueryService : IHabitSeriesQueryService
{
    private readonly Dictionary<(Guid Habit, SeriesWhat What, Guid? Field), List<SeriesDay>> _days = [];

    /// <summary>Che cosa è stato chiesto, in ordine: prova anche che una colonna chiusa non chiede niente.</summary>
    public List<(Guid Habit, SeriesWhat What, Guid? Field, DateOnly First, DateOnly Last)> Asked { get; } = [];

    /// <summary>Se impostato, la risposta lo aspetta: un test tiene un caricamento a metà.</summary>
    public Func<Task>? Gate { get; set; }

    public void Add(Guid habit, SeriesWhat what, DateOnly day, params decimal[] values) => Add(habit, what, null, day, values);

    public void Add(Guid habit, SeriesWhat what, Guid? field, DateOnly day, params decimal[] values)
    {
        if (!_days.TryGetValue((habit, what, field), out var list)) _days[(habit, what, field)] = list = [];
        list.Add(new SeriesDay(day, values.Length, values.Sum(), values.Max(), values[^1]));
    }

    public async ValueTask<IReadOnlyList<SeriesDay>> GetAsync(
        Guid? habitNodeId, SeriesWhat what, Guid? measureId, DateOnly first, DateOnly last, CancellationToken ct = default)
    {
        var habit = habitNodeId ?? Guid.Empty;
        Asked.Add((habit, what, measureId, first, last));
        if (Gate is { } gate) await gate().ConfigureAwait(true);
        return _days.TryGetValue((habit, what, measureId), out var list)
            ? list.Where(d => d.Day >= first && d.Day <= last).OrderBy(d => d.Day).ToList() : [];
    }
}
