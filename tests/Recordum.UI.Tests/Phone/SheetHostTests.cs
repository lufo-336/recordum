using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentAssertions;
using Recordum.Presentation.Resources;
using Recordum.UI.Phone;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Phone;

/// <summary>Il foglio dal basso e la conferma del telefono (Task 6 dell'onda 4).</summary>
public class SheetHostTests
{
    private static (Window Window, SheetHost Host) Show()
    {
        var host = new SheetHost();
        var window = new Window { Width = 360, Height = 780, Content = host };
        window.Show();
        Pump();
        return (window, host);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static Button ButtonWith(Visual root, string text) =>
        root.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text));

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public async Task Show_opens_and_Close_resolves_with_the_result()
    {
        var (window, host) = Show();
        try
        {
            var shown = host.ShowAsync(new TextBlock { Text = "dentro" });
            Pump();
            host.IsOpen.Should().BeTrue();
            window.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.Text == "dentro");

            host.Close(42);
            (await shown).Should().Be(42);
            host.IsOpen.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_the_scrim_resolves_null()
    {
        var (window, host) = Show();
        try
        {
            var shown = host.ShowAsync(new TextBlock { Text = "dentro" });
            Pump();

            // In alto c'è solo lo sfondo: il foglio sta in basso.
            window.MouseDown(new Point(180, 40), MouseButton.Left);
            window.MouseUp(new Point(180, 40), MouseButton.Left);
            Pump();

            shown.IsCompleted.Should().BeTrue();
            (await shown).Should().BeNull();
            host.IsOpen.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Tapping_inside_the_sheet_does_not_close_it()
    {
        var (window, host) = Show();
        try
        {
            var content = new Border { Height = 120 };
            var shown = host.ShowAsync(content);
            Pump();

            var center = content.TranslatePoint(new Point(content.Bounds.Width / 2, 60), window)!.Value;
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            Pump();

            shown.IsCompleted.Should().BeFalse();
            host.Close(null);
            await shown;
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_second_Show_closes_the_first_with_null()
    {
        var (window, host) = Show();
        try
        {
            var first = host.ShowAsync(new TextBlock());
            var second = host.ShowAsync(new TextBlock());
            (await first).Should().BeNull();
            host.IsOpen.Should().BeTrue();
            host.Close("ok");
            (await second).Should().Be("ok");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Confirm_returns_true_only_on_the_destructive_button()
    {
        using var _ = TestCulture.Pin();
        var (window, host) = Show();
        try
        {
            var dialog = new PhoneConfirmationDialog(() => host);

            var yes = dialog.ConfirmAsync("Eliminare definitivamente?", "«Lettura» verrà rimossa.", Strings.Confirm_Delete);
            Pump();
            window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
                .Should().Contain(["Eliminare definitivamente?", "«Lettura» verrà rimossa."]);
            Click(ButtonWith(window, Strings.Confirm_Delete));
            (await yes).Should().BeTrue();

            var no = dialog.ConfirmAsync("t", "m", Strings.Confirm_Delete);
            Pump();
            Click(ButtonWith(window, Strings.Dialog_Cancel));
            (await no).Should().BeFalse();

            var dismissed = dialog.ConfirmAsync("t", "m", Strings.Confirm_Delete);
            Pump();
            host.Close(null);   // indietro o tocco sullo sfondo
            (await dismissed).Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Confirm_without_a_sheet_host_is_false()
    {
        (await new PhoneConfirmationDialog(() => null).ConfirmAsync("t", "m", Strings.Confirm_Delete)).Should().BeFalse();
    }

    [AvaloniaFact]
    public async Task Confirm_sheet_shows_the_action_verb_and_cancel()
    {
        using var _ = TestCulture.Pin();
        var (window, host) = Show();
        try
        {
            var dialog = new PhoneConfirmationDialog(() => host);
            var asked = dialog.ConfirmAsync("t", "m", Strings.Confirm_Discard);
            Pump();

            var discard = ButtonWith(window, Strings.Confirm_Discard);
            var cancel = ButtonWith(window, Strings.Dialog_Cancel);
            discard.TranslatePoint(new Point(0, 0), window)!.Value.Y
                .Should().BeLessThan(cancel.TranslatePoint(new Point(0, 0), window)!.Value.Y);

            host.Close(null);
            await asked;
        }
        finally { window.Close(); }
    }

    [Theory]
    [InlineData(800, 497.0, 48, 303)]   // S21: tastiera aperta dalla 497 → il foglio sta sopra la tastiera
    [InlineData(800, null, 48, 48)]     // chiusa → il bordo sicuro di sotto
    [InlineData(800, 820.0, 48, 48)]    // tastiera "aperta" fuori dalla vista: vale il bordo sicuro
    public void Bottom_inset_follows_the_keyboard_then_the_safe_area(double view, double? keyboardTop, double safe, double expected) =>
        SheetHost.BottomInset(view, keyboardTop, safe).Should().Be(expected);

    [AvaloniaFact]
    public async Task A_sheet_on_a_detached_layer_resolves_null_at_once()
    {
        // Cornice buttata da RebuildShell: nessuno chiuderebbe il foglio, l'attesa resterebbe appesa.
        var host = new SheetHost();
        var shown = host.ShowAsync(new TextBlock());
        shown.IsCompleted.Should().BeTrue();
        (await shown).Should().BeNull();
        host.IsOpen.Should().BeFalse();
    }

    // Copre punto 5 della review: CloseAll chiude sia l'overlay di conferma sia il foglio principale.
    [AvaloniaFact]
    public async Task CloseAll_closes_both_overlay_and_base_sheet()
    {
        var (window, host) = Show();
        try
        {
            var baseTask = host.ShowAsync(new TextBlock { Text = "base" });
            Pump();
            var overlayTask = host.ShowOverlayAsync(new TextBlock { Text = "overlay" });
            Pump();

            host.CloseAll(null);
            Pump();

            overlayTask.IsCompleted.Should().BeTrue();
            baseTask.IsCompleted.Should().BeTrue();
            (await overlayTask).Should().BeNull();
            (await baseTask).Should().BeNull();
            host.IsOpen.Should().BeFalse();
        }
        finally { window.Close(); }
    }
}
