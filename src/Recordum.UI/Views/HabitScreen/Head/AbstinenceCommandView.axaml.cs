using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Recordum.Presentation.ViewModels.HabitScreen.QuickAdd;
using Recordum.Presentation;

namespace Recordum.UI.Views.HabitScreen.Head;

public partial class AbstinenceCommandView : UserControl
{
    private AbstinenceQuickAddViewModel? _subscribed;

    public AbstinenceCommandView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Listen(this.IsAttachedToVisualTree());
    }

    // Nasce col suo ViewModel già scritto e a ogni cambio di scheda si butta via: ascolta solo finché è a schermo, sennò il
    // ViewModel della scheda se le tiene tutte.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Listen(true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Listen(false);
        base.OnDetachedFromVisualTree(e);
    }

    private void Listen(bool onScreen)
    {
        if (_subscribed is not null) _subscribed.LapsePromptRequested -= OnLapsePromptRequested;
        _subscribed = onScreen ? DataContext as AbstinenceQuickAddViewModel : null;
        if (_subscribed is not null) _subscribed.LapsePromptRequested += OnLapsePromptRequested;
        ShowPendingLapsePrompt();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ShowPendingLapsePrompt();
    }

    private void OnLapsePromptRequested(object? sender, EventArgs e) => ShowPendingLapsePrompt();

    /// <summary>Sul telefono la ricaduta si segna nel suo foglio (onda 5, Task 4): il pulsante perde il flyout del computer
    /// e chiama <paramref name="open"/>.</summary>
    public void UseSheetForLapse(EventHandler<RoutedEventArgs> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        LapseButton.Flyout = null;
        LapseButton.Click += open;
    }

    // La domanda può arrivare prima della vista (schermata appena aperta dalla Home): aspetta nel view model e si apre
    // quando il pulsante è a schermo.
    private void ShowPendingLapsePrompt()
    {
        if (!IsLoaded || _subscribed is null || !_subscribed.TakeLapsePrompt()) return;
        LapseButton.Flyout?.ShowAt(LapseButton);
    }

    // Il contenuto di un Flyout non eredita il DataContext in modo affidabile: il giorno scelto si scrive qui.
    private void OnLapseFlyoutOpening(object? sender, EventArgs e)
    {
        if (sender is not Flyout { Content: Panel panel }) return;
        var note = panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Tag as string == "LapseOn");
        if (note is null) return;
        var text = (DataContext as AbstinenceQuickAddViewModel)?.LapseOnDisplay ?? string.Empty;
        note.Text = text;
        note.IsVisible = text.Length > 0;
    }

    private async void OnConfirmLapse(object? sender, RoutedEventArgs e)
    {
        try
        {
            LapseButton.Flyout?.Hide();
            if (DataContext is AbstinenceQuickAddViewModel vm) await vm.LapseCommand.ExecuteAsync(null);
        }
        catch (Exception ex) { FailureLog.Write("OnConfirmLapse failed", ex); }
    }
}
