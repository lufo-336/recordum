using Recordum.Core.Models;

namespace Recordum.Core.Abstractions.Services;

/// <summary>What only makes sense with a field, and goes away with it.</summary>
public sealed record MetricUsage(int Values, bool HasGoal, int ChartLines);

public interface IMetricDefinitionService
{
    ValueTask<Guid> CreateAsync(MetricDefinition draft, CancellationToken ct = default);
    ValueTask UpdateAsync(Guid id, Action<MetricDefinition> mutate, CancellationToken ct = default);

    /// <summary>What <see cref="DeleteAsync"/> would take away: a screen asks first when it is not nothing.</summary>
    ValueTask<MetricUsage> GetUsageAsync(Guid id, CancellationToken ct = default);

    /// <summary>Deletes the field with its recorded values, the goals that count it and its lines in the charts. The records stay.</summary>
    ValueTask DeleteAsync(Guid id, CancellationToken ct = default);
    ValueTask<IReadOnlyList<MetricDefinition>> ListByHabitAsync(Guid habitNodeId, CancellationToken ct = default);
}
