using Recordum.Core.Abstractions.Services;
using Recordum.Core.Models;
using Recordum.Core.Time;

namespace Recordum.Presentation.Services;

public static class CompletionDay
{
    /// <summary>Le registrazioni di <paramref name="day"/> nel confine dell'abitudine. RangeOf è semiaperta, il filtro
    /// del servizio inclusivo al millisecondo: -1 ms.</summary>
    public static ValueTask<IReadOnlyList<Completion>> ListAsync(
        ICompletionService completions, Guid habitNodeId, DayBoundary boundary, DateOnly day, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(completions);
        ArgumentNullException.ThrowIfNull(boundary);
        var (from, toExclusive) = boundary.RangeOf(day);
        return completions.ListByHabitAsync(habitNodeId, from, toExclusive.AddMilliseconds(-1), ct: ct);
    }
}
