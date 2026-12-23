using Avalonia.Controls;

namespace Recordum.UI.Phone;

/// <summary>Velo di "Blocca di nuovo" sopra la cornice del telefono: il database resta aperto sotto.</summary>
public sealed partial class LockOverlay : UserControl
{
    public LockOverlay() => InitializeComponent();

    internal void FocusPassphrase() => LockPassphraseBox.Focus();
}
