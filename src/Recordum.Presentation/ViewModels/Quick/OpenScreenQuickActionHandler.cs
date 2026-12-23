using Recordum.Core.Enums;

namespace Recordum.Presentation.ViewModels.Quick;

/// <summary>
/// Used for habit types where one-click recording doesn't make sense (Resistance / Journal / State).
/// Says OpenSheetOrScreen so the row click just opens the HabitScreen for the user to record via the QuickAdd panel.
/// </summary>
public sealed class OpenScreenQuickActionHandler(HabitType type) : IQuickActionHandler
{
    public HabitType HabitType { get; } = type;

    public ValueTask<QuickActionResult> ExecuteAsync(Guid habitNodeId, DateOnly? day, CancellationToken ct = default)
        => new(QuickActionResult.OpenSheetOrScreen);
}
