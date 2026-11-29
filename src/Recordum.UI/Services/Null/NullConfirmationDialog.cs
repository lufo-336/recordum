using Recordum.Presentation.Services;

namespace Recordum.UI.Services.Null;

/// <summary>Segnaposto finché il foglio di conferma non arriva al Task 6: mai una conferma silenziosa
/// (<c>false</c> annulla ogni eliminazione).</summary>
public sealed class NullConfirmationDialog : IConfirmationDialog
{
    public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(false);
}
