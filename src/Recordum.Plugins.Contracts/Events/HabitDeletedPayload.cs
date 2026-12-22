namespace Recordum.Plugins.Contracts.Events;

/// <summary>Raised for every habit that goes to the trash, the ones inside a trashed group included: whoever shows it closes it.</summary>
public sealed record HabitDeletedPayload(Guid HabitNodeId) : IEventPayload
{
    public EventName Name => WellKnownEvents.HabitDeleted;
}
