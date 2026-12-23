namespace Recordum.Presentation.Services;

/// <summary>Confirmation prompt. Abstracted so destructive flows stay unit-testable.</summary>
public interface IConfirmationDialog
{
    /// <summary><paramref name="confirmLabel"/> is the action verb on the confirming button; the other button always says Cancel.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmLabel);
}
