using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;

namespace Recordum.UI.Views;

/// <summary>Base delle finestre aperte in codice: nessun default dell'app imposta font e fondo, quindi senza questo
/// una finestra modale avrebbe il sans e il fondo Fluent invece di Font.Default e Brush.Background (anche in scuro).
/// Le finestre XAML li impostano a mano (MainWindow, UnlockWindow).</summary>
public class RecordumWindow : Window
{
    protected override Type StyleKeyOverride => typeof(Window);

    /// <summary>Esc chiude la finestra, come la X. In risalita e solo se nessuno l'ha preso: una tendina, un menu o una
    /// rinomina aperti si chiudono prima loro. Le finestre con un pulsante <c>IsCancel</c> non ne hanno bisogno.</summary>
    public bool ClosesOnEscape { get; set; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!ClosesOnEscape || e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    public RecordumWindow()
    {
        this[!FontFamilyProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("Font.Default");
        this[!BackgroundProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("Brush.Background");
    }
}
