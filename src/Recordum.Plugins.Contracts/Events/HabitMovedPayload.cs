namespace Recordum.Plugins.Contracts.Events;

/// <summary>Raised when a habit changes its place: another group, another position, in or out of the archive, back from the trash. Its own content is the same (that is <see cref="HabitUpdatedPayload"/>).</summary>
public sealed record HabitMovedPayload(Guid HabitNodeId) : IEventPayload
{
    public EventName Name => WellKnownEvents.HabitMoved;
}
