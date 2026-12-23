using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Recordum.UI.Behaviors;

/// <summary>Un testo tagliato coi puntini si legge intero passandoci sopra. Uno che ci sta tutto non apre un riquadro che
/// ripete quello che c'è già scritto. Si guarda quando arriva il puntatore: nella Home le righe sono centinaia, e la larghezza
/// cambia trascinando il divisore.</summary>
public sealed class TrimmedText
{
    public static readonly AttachedProperty<bool> ShowsTipProperty =
        AvaloniaProperty.RegisterAttached<TrimmedText, TextBlock, bool>("ShowsTip");

    static TrimmedText() => ShowsTipProperty.Changed.AddClassHandler<TextBlock>((text, e) =>
    {
        text.PointerEntered -= OnPointerEntered;
        if (e.GetNewValue<bool>()) text.PointerEntered += OnPointerEntered;
    });

    private TrimmedText() { }

    public static bool GetShowsTip(TextBlock text) => text.GetValue(ShowsTipProperty);

    public static void SetShowsTip(TextBlock text, bool value) => text.SetValue(ShowsTipProperty, value);

    private static void OnPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is TextBlock text)
            ToolTip.SetTip(text, text.TextLayout.TextLines.Any(line => line.HasCollapsed) ? text.Text : null);
    }
}
