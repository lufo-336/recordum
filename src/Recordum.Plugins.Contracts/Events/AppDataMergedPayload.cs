namespace Recordum.Plugins.Contracts.Events;

/// <summary>Raised once per merge round that brought something from the user's other devices. Anything may have changed or be
/// gone, and no <c>habit.*</c>, <c>completion.*</c> or <c>note.*</c> event follows: open views read their data again.</summary>
public sealed record AppDataMergedPayload : IEventPayload
{
    public EventName Name => WellKnownEvents.AppDataMerged;
}
