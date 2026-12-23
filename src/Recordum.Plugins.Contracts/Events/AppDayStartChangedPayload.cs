namespace Recordum.Plugins.Contracts.Events;

/// <summary>Raised when the app-wide start of the day (<c>daily_reset_time</c>, "HH:mm") changes: the day every record
/// belongs to is resolved from it, so views holding a "today" must read it again.</summary>
public sealed record AppDayStartChangedPayload(string DayStart) : IEventPayload
{
    public EventName Name => WellKnownEvents.AppDayStartChanged;
}
