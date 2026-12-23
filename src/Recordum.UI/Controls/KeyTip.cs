using Avalonia;
using Avalonia.Controls;

namespace Recordum.UI.Controls;

/// <summary>Un suggerimento che dice anche il tasto («Giorno prima (←)»). Un lettore di schermo lo legge dopo il nome, e su un
/// telefono non c'è nessun tasto da premere: lì non c'è.</summary>
public static class KeyTip
{
    public static readonly AttachedProperty<string?> TipProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Tip", typeof(KeyTip));

    static KeyTip()
    {
        TipProperty.Changed.AddClassHandler<Control>((c, _) => Apply(c));
        HomeRowsMetrics.TouchProperty.Changed.AddClassHandler<Control>((c, _) =>
        {
            if (c.IsSet(TipProperty)) Apply(c);
        });
    }

    public static string? GetTip(Control element) => element.GetValue(TipProperty);

    public static void SetTip(Control element, string? value) => element.SetValue(TipProperty, value);

    private static void Apply(Control element) =>
        ToolTip.SetTip(element, HomeRowsMetrics.GetTouch(element) ? null : GetTip(element));
}
