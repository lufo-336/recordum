namespace Recordum.Plugins.Contracts.Events;

/// <summary>Raised when a habit or a group is born, in the creator, from a template or as an empty group.</summary>
public sealed record HabitCreatedPayload(Guid HabitNodeId) : IEventPayload
{
    public EventName Name => WellKnownEvents.HabitCreated;
}
