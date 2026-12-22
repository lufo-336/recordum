using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using AvaloniaEdit;
using FluentAssertions;
using Recordum.UI.Controls;
using Recordum.UI.Tests.Fixtures;
using Xunit;

namespace Recordum.UI.Tests.Controls;

/// <summary>Il tasto destro nel diario: le stesse tre voci di ogni casella di testo dell'app.</summary>
public sealed class DiaryEditorMenuTests
{
    private static (DiaryEditor Editor, TextEditor Inner, Window Window) Show(string markdown, bool readOnly = false)
    {
        var editor = new DiaryEditor { Markdown = markdown, IsReadOnly = readOnly };
        var window = new Window { Width = 700, Height = 400, Content = editor };
        window.Show();
        PrivateDbHost.Pump();
        return (editor, editor.GetLogicalDescendants().OfType<TextEditor>().Single(), window);
    }

    /// <summary>Il punto del testo in cui sta una posizione del documento.</summary>
    private static Point At(TextEditor inner, Window window, int offset)
    {
        var view = inner.TextArea.TextView;
        var place = view.GetVisualPosition(new TextViewPosition(inner.Document.GetLocation(offset)), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle);
        return view.TranslatePoint(place - view.ScrollOffset, window)!.Value;
    }

    private static MenuFlyout RightClick(Window window, TextEditor inner, Point p)
    {
        window.MouseDown(p, MouseButton.Right);
        window.MouseUp(p, MouseButton.Right);
        PrivateDbHost.Pump();
        return inner.ContextFlyout.Should().BeOfType<MenuFlyout>().Subject;
    }

    private static MenuItem Item(MenuFlyout menu, string header) => menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == header);

    private static async Task ChooseAsync(MenuItem item)
    {
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Task.Delay(30);
        PrivateDbHost.Pump();
    }

    [AvaloniaFact]
    public async Task Cut_and_paste_work_with_the_mouse_alone()
    {
        using var culture = TestCulture.Pin();
        var (editor, inner, window) = Show("camminata al parco");
        inner.Focus();
        inner.Select(0, "camminata ".Length);

        var menu = RightClick(window, inner, At(inner, window, 3));
        menu.IsOpen.Should().BeTrue();
        menu.Items.OfType<MenuItem>().Select(i => i.Header).Should().Equal("Taglia", "Copia", "Incolla");
        await ChooseAsync(Item(menu, "Taglia"));
        editor.Markdown.Should().Be("al parco");
        (await window.Clipboard!.TryGetTextAsync()).Should().Be("camminata ");

        menu.Hide();
        inner.CaretOffset = 0;
        menu = RightClick(window, inner, At(inner, window, "al parco".Length));
        inner.CaretOffset.Should().Be("al parco".Length, "senza selezione si incolla dove si è cliccato");
        Item(menu, "Taglia").IsEnabled.Should().BeFalse("non c'è niente di selezionato");
        await ChooseAsync(Item(menu, "Incolla"));
        editor.Markdown.Should().Be("al parcocamminata ");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Cutting_nothing_takes_nothing_away()
    {
        // Un editor di codice con Ctrl+X senza selezione porta via la riga: qui la riga è un paragrafo intero.
        var (editor, inner, window) = Show("un paragrafo lungo\nun altro");
        inner.TextArea.Focus();
        inner.CaretOffset = 3;
        await window.Clipboard!.SetTextAsync("prima");

        inner.Cut();
        inner.Copy();
        await Task.Delay(30);
        PrivateDbHost.Pump();

        editor.Markdown.Should().Be("un paragrafo lungo\nun altro");
        (await window.Clipboard!.TryGetTextAsync()).Should().Be("prima", "e gli appunti restano quelli di prima");
        window.Close();
    }

    [AvaloniaFact]
    public void A_text_to_read_can_only_be_copied()
    {
        using var culture = TestCulture.Pin();
        var (_, inner, window) = Show("letta e riletta", readOnly: true);

        inner.Select(0, 5);
        var menu = RightClick(window, inner, At(inner, window, 2));
        menu.IsOpen.Should().BeTrue();
        menu.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => i.Header).Should().Equal("Copia");
        menu.Hide();

        inner.Select(0, 0);
        RightClick(window, inner, At(inner, window, 2)).IsOpen.Should().BeFalse("un menu di sole voci spente non dice niente");
        window.Close();
    }
}
