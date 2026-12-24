using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Recordum.UI.Behaviors;

/// <summary>La risposta a un gesto si porta sotto gli occhi quando compare: le pagine sono più alte della finestra, e chi ha premuto
/// in fondo non vedrebbe che qualcosa non è riuscito. Dove non si scorre non fa niente.</summary>
public sealed class InSight
{
    public static readonly AttachedProperty<bool> WhenShownProperty =
        AvaloniaProperty.RegisterAttached<InSight, TextBlock, bool>("WhenShown");

    static InSight() => WhenShownProperty.Changed.AddClassHandler<TextBlock>((text, e) =>
    {
        text.PropertyChanged -= OnChanged;
        if (e.GetNewValue<bool>()) text.PropertyChanged += OnChanged;
    });

    private InSight() { }

    public static bool GetWhenShown(TextBlock text) => text.GetValue(WhenShownProperty);

    public static void SetWhenShown(TextBlock text, bool value) => text.SetValue(WhenShownProperty, value);

    private static void OnChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (sender is TextBlock text && (e.Property == Visual.IsVisibleProperty || e.Property == TextBlock.TextProperty)) Show(text);
    }

    /// <summary>Dopo la disposizione: appena comparso non ha ancora una misura. Con un po' di respiro sopra e sotto.</summary>
    public static void Show(Control c) => Dispatcher.UIThread.Post(() =>
    {
        if (c is { IsEffectivelyVisible: true, Bounds.Height: > 0 }) c.BringIntoView(new Rect(c.Bounds.Size).Inflate(new Thickness(0, 12)));
    }, DispatcherPriority.Loaded);

    /// <summary>La tastiera ha accorciato la pagina, e il campo in cui si scrive può essere finito sotto il bordo (TEL5-4). Si porta in vista la
    /// riga del cursore, non il campo intero: di una nota lunga si vedrebbe l'inizio.</summary>
    public static void ShowWhereWriting(Visual near) => Dispatcher.UIThread.Post(() =>
    {
        if (TopLevel.GetTopLevel(near)?.FocusManager?.GetFocusedElement() is not TextBox { IsEffectivelyVisible: true } field
            || field.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is not { } text) return;
        var line = text.TextLayout.HitTestTextPosition(text.CaretIndex);
        // Lo chiede il campo e non il testo: il campo ha uno scorrimento suo, che si terrebbe la richiesta.
        if (text.TranslatePoint(line.Position, field) is { } at)
            field.BringIntoView(new Rect(at, line.Size).Inflate(new Thickness(0, 24)));
    }, DispatcherPriority.Loaded);
}
