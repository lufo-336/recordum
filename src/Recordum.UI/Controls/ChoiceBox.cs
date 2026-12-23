using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Recordum.UI.Controls;

/// <summary>La casella a discesa dell'app. Quella di Avalonia dice al lettore di schermo il ToString() della voce scelta
/// («Daily», «Recordum.…ChartMeasure»); questa dice le parole che si vedono. E quella di Avalonia, con <c>SelectedValue</c>,
/// ogni volta che le cambia l'elenco scrive prima null e poi di nuovo il valore, e se il valore non è nell'elenco lascia il
/// null: questa, con <see cref="Value"/>, scrive soltanto una voce scelta.</summary>
public sealed class ChoiceBox : ComboBox
{
    /// <summary>Il valore della voce scelta, letto con <see cref="Avalonia.Controls.Primitives.SelectingItemsControl.SelectedValueBinding"/>.
    /// Si lega questo e mai <c>SelectedValue</c>. Un valore che nell'elenco non c'è resta dov'è, e la casella è vuota.</summary>
    public static readonly StyledProperty<object?> ValueProperty =
        AvaloniaProperty.Register<ChoiceBox, object?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    private bool _followPending;
    private bool _changingList;

    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        var was = _changingList;
        _changingList |= change.Property == ItemsSourceProperty;
        base.OnPropertyChanged(change);
        _changingList = was;
        // Chi lega SelectedItem non ha un SelectedValueBinding, e qui non lo riguarda niente.
        if (SelectedValueBinding is null) return;
        if (change.Property == ValueProperty) Follow();
        else if (change.Property == SelectedValueProperty)
        {
            // Un null non lo sceglie nessuno: è la casella che perde l'elenco. E mentre cambia riga o elenco la casella ridice per
            // un attimo la scelta di prima, che nella riga nuova sarebbe il valore di un'altra abitudine.
            if (_changingList || change.NewValue is not { } picked) return;
            SetCurrentValue(ValueProperty, picked);
            // Chi la riceve può non accettarla («Nuova unità…» apre una scheda): per il binding non è cambiato niente, e la casella
            // terrebbe scritta la voce rifiutata. Si rilegge ciò che è rimasto, a scelta finita.
            Dispatcher.UIThread.Post(() => BindingOperations.GetBindingExpressionBase(this, ValueProperty)?.UpdateTarget());
        }
        else if ((change.Property == ItemCountProperty || change.Property == ItemsSourceProperty) && !_followPending)
        {
            // Dopo che la casella ha finito di contare le voci nuove: scegliere mentre conta sposterebbe la scelta di un posto.
            _followPending = true;
            Dispatcher.UIThread.Post(() => { _followPending = false; Follow(); });
        }
    }

    protected override void OnDataContextBeginUpdate()
    {
        _changingList = true;
        base.OnDataContextBeginUpdate();
    }

    protected override void OnDataContextEndUpdate()
    {
        base.OnDataContextEndUpdate();
        _changingList = false;
        if (SelectedValueBinding is not null) Follow();
    }

    private void Follow()
    {
        if (Value is null ? SelectedItem is null : SelectedItem is not null && Equals(SelectedValue, Value)) return;
        SetCurrentValue(SelectedValueProperty, null);   // lo stesso valore due volte di fila non farebbe cercare la voce
        SetCurrentValue(SelectedValueProperty, Value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    // Chiusa, nell'albero della casella c'è solo la voce scelta: l'elenco sta nel suo popup.
    private string? Shown => SelectedItem is null
        ? null
        : string.Join(' ', this.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private sealed class Peer(ChoiceBox owner) : ComboBoxAutomationPeer(owner), IValueProvider
    {
        private ShownChoicePeer? _shown;

        string? IValueProvider.Value => owner.Shown;

        protected override IReadOnlyList<AutomationPeer>? GetSelectionCore() =>
            owner.IsDropDownOpen ? base.GetSelectionCore()
            : owner.SelectedItem is null ? null
            : [_shown ??= new ShownChoicePeer(this, owner)];
    }

    /// <summary>La voce scelta di una casella chiusa, che non ha una riga sua.</summary>
    private sealed class ShownChoicePeer(Peer box, ChoiceBox owner) : UnrealizedElementAutomationPeer
    {
        protected override string? GetNameCore() => owner.Shown;
        protected override AutomationPeer? GetParentCore() => box;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;
        protected override string GetClassNameCore() => nameof(ComboBoxItem);
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
        protected override string? GetAutomationIdCore() => null;
        protected override AutomationPeer? GetLabeledByCore() => null;
    }
}
