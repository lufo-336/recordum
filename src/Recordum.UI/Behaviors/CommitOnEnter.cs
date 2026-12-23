using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;

namespace Recordum.UI.Behaviors;

/// <summary>Invio in un campo di testo a riga singola lo conferma: si toglie il fuoco, e il binding <c>LostFocus</c> scrive.</summary>
internal static class CommitOnEnter
{
    public static void Watch(Control root)
    {
        // Il fuoco passa alla radice (focalizzabile ma fuori dal giro del Tab).
        root.Focusable = true;
        root.IsTabStop = false;
        root.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false }) root.Focus();
        });
    }

    /// <summary>Uscendo da un campo si vede ciò che è stato capito («4» diventa «04:00», un campo svuotato torna com'era).
    /// Il binding da solo non basta: se il valore capito è quello che c'era già, per lui non è cambiato niente e il campo
    /// resta com'è stato scritto. L'evento sale dal campo, quindi il binding ha già scritto.</summary>
    public static void ShowWhatWasUnderstood(Control root) =>
        root.AddHandler(InputElement.LostFocusEvent, (_, e) =>
        {
            if (e.Source is TextBox box) BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateTarget();
        });
}
