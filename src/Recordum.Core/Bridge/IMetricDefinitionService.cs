using Recordum.Core.Models;

namespace Recordum.Core.Bridge;

/// <summary>What uses a field.</summary>
public sealed record MetricUsage(int Values, bool HasGoal, int ChartLines);

public interface IMetricDefinitionService
{
    ValueTask<Guid> CreateAsync(MetricDefinition draft, CancellationToken ct = default);
    ValueTask UpdateAsync(Guid id, Action<MetricDefinition> mutate, CancellationToken ct = default);

    /// <summary>Who uses the field: a screen asks before <see cref="DeleteAsync"/> when it is not nobody.</summary>
    ValueTask<MetricUsage> GetUsageAsync(Guid id, CancellationToken ct = default);

    /// <summary>Takes the field away. Its recorded values and its lines in the charts stay, a goal that counts it is closed.</summary>
    ValueTask DeleteAsync(Guid id, CancellationToken ct = default);

    /// <param name="includeRemoved">Also the fields taken away, last: whoever shows the records needs their names.</param>
    ValueTask<IReadOnlyList<MetricDefinition>> ListByHabitAsync(Guid habitNodeId, bool includeRemoved = false, CancellationToken ct = default);
}
