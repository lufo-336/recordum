using Recordum.Core.Enums;

namespace Recordum.Presentation.ViewModels.Quick;

public interface IQuickActionHandler
{
    HabitType HabitType { get; }

    /// <summary>
    /// Performs the per-type quick action triggered from the Home row icon and says what it did
    /// (<see cref="QuickActionResult.Handled"/> false: open the sheet or the screen), with what "Undo" must remove.
    /// <paramref name="day"/> is the day to record on; <c>null</c> means today (the habit's own day boundary).
    /// </summary>
    ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default);
}
