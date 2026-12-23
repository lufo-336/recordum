namespace Recordum.Core.Errors;

/// <summary>
/// Thrown when an abstinence is started on a day that a closed period still covers, or that comes before one.
/// </summary>
public sealed class AbstinenceStartBeforeLastEndException(Guid habitNodeId, DateOnly day)
    : RecordumDomainException($"The previous abstinence period of HabitNode {habitNodeId} had not ended on {day:yyyy-MM-dd}.")
{
    public Guid HabitNodeId { get; } = habitNodeId;

    public DateOnly Day { get; } = day;
}
