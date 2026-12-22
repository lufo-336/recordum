using Avalonia.Controls;
using Avalonia.Input.Platform;
using Recordum.UI.Diagnostics;

namespace Recordum.UI.Services;

/// <summary>Gli appunti del sistema attraverso la finestra in primo piano. Senza finestra (headless, avvio) non fa niente.</summary>
public sealed class AvaloniaClipboard(Func<Window?> ownerResolver) : Presentation.Services.IClipboard
{
    public async void SetText(string text)
    {
        try
        {
            if (ownerResolver()?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
        }
#pragma warning disable CA1031 // gestore async void: su Linux gli appunti possono non rispondere, e non è un motivo per chiudersi
        catch (Exception ex)
#pragma warning restore CA1031
        {
            CrashLogger.Log("AvaloniaClipboard.SetText", ex);
        }
    }
}
