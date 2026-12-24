using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input.TextInput;

namespace Recordum.UI.Controls;

/// <summary>Campo per passphrase e segreti (TEL5-28). Un <see cref="TextBox"/> con <see cref="TextBox.PasswordChar"/>
/// copre il testo a schermo, ma in Avalonia 12.1.2 il suo peer di automazione restituisce <c>Owner.Text</c>: su Android
/// finisce in chiaro in <c>AccessibilityNodeInfo.Text</c>, leggibile da qualunque servizio di accessibilità installato
/// (visto con <c>uiautomator dump</c> sul Galaxy, 2026-12-15). Qui l'automazione vede solo il carattere di copertura,
/// tanti quanti i caratteri scritti, come lo schermo. Stesso aspetto di un <see cref="TextBox"/> (tema e stili).
/// <para>Copre, ma da solo non dice alla tastiera che è un segreto: quella di Android correggeva le parole sotto i pallini («qundo» diventava
/// «quando», visto sul Galaxy il 2026-12-24) e le imparava. Una passphrase cambiata di nascosto non apre più i dati.</para></summary>
public class SecretTextBox : TextBox
{
    public SecretTextBox()
    {
        TextInputOptions.SetContentType(this, TextInputContentType.Password);
        TextInputOptions.SetShowSuggestions(this, false);
        TextInputOptions.SetIsSensitive(this, true);
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override AutomationPeer OnCreateAutomationPeer() => new SecretTextBoxAutomationPeer(this);

    /// <summary>Quello che si vede a schermo: il testo coperto, oppure il testo se è rivelato o non c'è copertura.</summary>
    internal string? VisibleText =>
        PasswordChar == default || RevealPassword || Text is null ? Text : new string(PasswordChar, Text.Length);

    private sealed class SecretTextBoxAutomationPeer(SecretTextBox owner) : TextBoxAutomationPeer(owner), IValueProvider
    {
        private SecretTextBox Box => (SecretTextBox)Owner;

        string? IValueProvider.Value => Box.VisibleText;

        // Android (ActionSetText) scrive Value + testo nuovo: se il valore comincia con la copertura attuale, si aggiunge
        // al testo vero solo il resto, così nella passphrase non entrano mai i caratteri di copertura.
        void IValueProvider.SetValue(string? value)
        {
            var mask = Box.VisibleText;
            if (value is not null && !string.IsNullOrEmpty(mask) && !ReferenceEquals(mask, Box.Text)
                && value.StartsWith(mask, StringComparison.Ordinal))
                Box.Text = Box.Text + value[mask.Length..];
            else
                Box.Text = value;
        }

        // Il peer base solleva ValueProperty con il testo vero: lo si sostituisce con la copertura.
        protected override void OwnerPropertyChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == TextBox.TextProperty)
            {
                static string? Cover(object? v, SecretTextBox b) =>
                    v is string s && b.PasswordChar != default && !b.RevealPassword ? new string(b.PasswordChar, s.Length) : v as string;
                RaisePropertyChangedEvent(Avalonia.Automation.ValuePatternIdentifiers.ValueProperty,
                    Cover(e.OldValue, Box), Cover(e.NewValue, Box));
            }
        }
    }
}
