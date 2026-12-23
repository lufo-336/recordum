using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Recordum.UI.Views.HabitScreen.Head;

/// <summary>Antenato dei comandi di registrazione: il suo <c>DataContext</c> è lo <c>HabitScreenViewModel</c>.
/// Lo sono la testa del computer, la pagina del telefono e il foglio di registrazione.</summary>
public class HabitCommandScope : UserControl
{
    public static readonly StyledProperty<HorizontalAlignment> CommandAlignmentProperty =
        AvaloniaProperty.Register<HabitCommandScope, HorizontalAlignment>(nameof(CommandAlignment), HorizontalAlignment.Right);

    /// <summary>Allineamento dei comandi dentro questo antenato: a destra nella testa del computer, <c>Stretch</c> sul telefono.</summary>
    public HorizontalAlignment CommandAlignment
    {
        get => GetValue(CommandAlignmentProperty);
        set => SetValue(CommandAlignmentProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(UserControl);
}
