using Avalonia.Controls;

namespace Recordum.UI.Views.Settings;

/// <summary>Foglio dal basso per confermare con la passphrase un abbassamento della protezione in Impostazioni › Sicurezza.</summary>
public sealed partial class SecurityConfirmSheet : UserControl
{
    public SecurityConfirmSheet() => InitializeComponent();

    internal void FocusPassphrase() => ConfirmPassphraseBox.Focus();
}
