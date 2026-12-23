using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitBuilder;

namespace Recordum.UI.Controls;

/// <summary>La scheda di un'unità dell'utente, nel creatore e in Configura: il <c>DataContext</c> è la scheda aperta
/// (<see cref="NewUnitFormViewModel"/>) o null, e allora non si vede. Invio conferma, Esc la chiude.</summary>
public partial class UnitForm : UserControl
{
    public static readonly StyledProperty<ICommand?> ConfirmProperty = AvaloniaProperty.Register<UnitForm, ICommand?>(nameof(Confirm));
    public static readonly StyledProperty<ICommand?> CancelProperty = AvaloniaProperty.Register<UnitForm, ICommand?>(nameof(Cancel));

    /// <summary>Dove torna il fuoco quando la scheda si chiude con il fuoco dentro.</summary>
    public static readonly StyledProperty<Control?> ReturnFocusToProperty = AvaloniaProperty.Register<UnitForm, Control?>(nameof(ReturnFocusTo));

    public ICommand? Confirm { get => GetValue(ConfirmProperty); set => SetValue(ConfirmProperty, value); }
    public ICommand? Cancel { get => GetValue(CancelProperty); set => SetValue(CancelProperty, value); }
    public Control? ReturnFocusTo { get => GetValue(ReturnFocusToProperty); set => SetValue(ReturnFocusToProperty, value); }

    private bool _open;

    public UnitForm() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        var open = DataContext is NewUnitFormViewModel;
        if (open == _open) return;
        _open = open;
        // A giro finito: la casella a discesa, chiudendosi, si riprende il fuoco.
        Dispatcher.UIThread.Post(open ? StartWriting : GiveFocusBack, DispatcherPriority.Loaded);
    }

    private void StartWriting()
    {
        if (!UnitFormName.IsEffectivelyVisible) return;
        UnitFormName.Focus();
        UnitFormName.CaretIndex = UnitFormName.Text?.Length ?? 0;
    }

    // Chi ha chiuso la scheda cambiando il tipo del campo sta già altrove: lì il fuoco non si tocca.
    private void GiveFocusBack()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        if (top.FocusManager?.GetFocusedElement() is Visual v && v != top && v.IsEffectivelyVisible) return;
        ReturnFocusTo?.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not NewUnitFormViewModel form) return;
        if (e.Key == Key.Escape) Cancel?.Execute(null);
        else if (e.Key == Key.Enter && e.Source is TextBox) { if (form.CanConfirm) Confirm?.Execute(null); }
        else return;
        e.Handled = true;
    }
}
